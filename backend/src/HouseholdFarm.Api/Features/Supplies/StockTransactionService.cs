using HouseholdFarm.Api.Common.Auditing;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Seasons;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Supplies;

public sealed class StockTransactionService(
    AppDbContext db,
    ICurrentUser currentUser,
    IAuditLogger audit,
    ISeasonStateGuard seasonStateGuard,
    StockLedger ledger,
    StockOperations operations) : IStockTransactionService
{
    public async Task<PagedResult<StockTransactionListItem>> GetListAsync(StockTransactionQuery query, CancellationToken ct)
    {
        currentUser.EnsureCanManageStock();

        var transactions = db.StockTransactions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var prefix = query.Search.Trim().ToUpperInvariant();
            var pattern = SearchPatterns.Contains(query.Search);
            transactions = transactions.Where(t => t.Code.StartsWith(prefix)
                || EF.Functions.ILike(t.Supply.Name, pattern, SearchPatterns.EscapeCharacter)
                || EF.Functions.ILike(t.Supply.Code, pattern, SearchPatterns.EscapeCharacter));
        }

        if (query.IncludeVoided != true)
        {
            transactions = transactions.Where(t => t.VoidedAt == null);
        }

        if (query.SupplyId is { } supplyId)
        {
            transactions = transactions.Where(t => t.SupplyId == supplyId);
        }

        if (query.Type is { } type)
        {
            transactions = transactions.Where(t => t.Type == type);
        }

        if (query.SeasonId is { } seasonId)
        {
            transactions = transactions.Where(t => t.SeasonId == seasonId);
        }

        if (query.From is { } from)
        {
            transactions = transactions.Where(t => t.TransactionDate >= from);
        }

        if (query.To is { } to)
        {
            transactions = transactions.Where(t => t.TransactionDate <= to);
        }

        return await transactions
            .OrderByDescending(t => t.TransactionDate)
            .ThenByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Select(t => new StockTransactionListItem(
                t.Id,
                t.Code,
                t.TransactionDate,
                t.SupplyId,
                t.Supply.Code,
                t.Supply.Name,
                t.Supply.Unit,
                t.Type,
                t.Quantity,
                t.UnitCost,
                t.TotalCost,
                t.SeasonId,
                t.Season == null ? null : t.Season.Code,
                t.Season == null ? null : t.Season.Crop.Name,
                t.Season == null ? null : t.Season.Plot.Code,
                t.Season == null ? null : t.Season.StartDate,
                t.Reason,
                t.Note,
                t.VoidedAt,
                t.VoidReason,
                db.FarmTaskSupplyUsages.Any(u => u.StockTransactionId == t.Id)))
            .ToPagedResultAsync(query, ct);
    }

    public async Task<StockTransactionResponse> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureCanManageStock();

        var transaction = await db.StockTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("giao dịch kho");
        return await ToResponseAsync(transaction, ct);
    }

    public Task<StockTransactionResponse> CreateAsync(CreateStockTransactionRequest request, CancellationToken ct)
    {
        currentUser.EnsureCanManageStock();

        return request.Type switch
        {
            StockTransactionType.In => StockInAsync(request, ct),
            StockTransactionType.Out => StockOutAsync(request, ct),
            StockTransactionType.Adjustment => AdjustAsync(request, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Type, null),
        };
    }

    public async Task<StockTransactionResponse> VoidAsync(Guid id, VoidStockTransactionRequest request, CancellationToken ct)
    {
        currentUser.EnsureCanManageStock();

        var target = await db.StockTransactions
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new
            {
                t.SupplyId,
                t.SeasonId,
                t.VoidedAt,
                IsFromFarmTask = db.FarmTaskSupplyUsages.Any(u => u.StockTransactionId == t.Id),
            })
            .SingleOrDefaultAsync(ct)
            ?? throw AppException.NotFound("giao dịch kho");

        // Báo trước khi kiểm tra mùa vụ: hủy lần hai, hoặc hủy giao dịch của công việc thì lý do thật là ở đây,
        // không phải vì mùa vụ đã chốt.
        if (target.VoidedAt is not null)
        {
            throw StockOperations.AlreadyVoided();
        }

        if (target.IsFromFarmTask)
        {
            // BR-TSK-11: dòng vật tư của công việc đang trỏ tới giao dịch này, hủy ở đây sẽ làm công việc sai với kho.
            throw new AppException(
                ErrorCodes.StockTxManagedByTask,
                "Giao dịch xuất này sinh từ công việc. Hãy sửa lượng vật tư đã dùng trong công việc đó.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        if (target.SeasonId is { } seasonId)
        {
            // BR-GEN-12: khóa seasons trước supplies, để mùa vụ không bị chốt, hủy giữa lúc kiểm tra và lúc ghi.
            await seasonStateGuard.EnsureOperationAllowedAsync(seasonId, SeasonOperation.StockOut, forUpdate: true, ct);
        }

        var supply = await ledger.LockSupplyAsync(target.SupplyId, ct);
        var transaction = await operations.ReadForVoidAsync(id, ct);

        await operations.VoidAsync(transaction, supply, request.Reason, ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await ToResponseAsync(transaction, ct);
    }

    private async Task<StockTransactionResponse> StockInAsync(CreateStockTransactionRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // BR-GEN-12: khóa trước khi tính tồn, để hai lần nhập cùng lúc không tính giá bình quân trên cùng một mức tồn.
        var supply = await ledger.LockSupplyAsync(request.SupplyId, ct);

        // Tìm sau khi khóa: yêu cầu gửi trùng đang chờ khóa phải thấy giao dịch lần trước vừa lưu (BR-GEN-10).
        if (await db.StockTransactions.FindByRequestIdAsync(request.RequestId, ct) is { } existing)
        {
            return await ToResponseAsync(existing, ct);
        }

        EnsureActive(supply);

        var transaction = await AddStockInAsync(
            supply,
            request.Quantity,
            request.UnitCost!.Value,
            request.TransactionDate!.Value,
            TrimToNull(request.Note),
            request.RequestId,
            ct);

        return await SaveAsync(transaction, tx.CommitAsync, ct);
    }

    // BR-SUP-05: không gắn mùa vụ, không tạo chi phí mùa vụ; cập nhật giá vốn bình quân. Bên gọi đã khóa dòng vật tư.
    private async Task<StockTransaction> AddStockInAsync(
        Supply supply,
        decimal quantity,
        decimal unitCost,
        DateOnly transactionDate,
        string? note,
        Guid requestId,
        CancellationToken ct)
    {
        var stock = await db.StockTransactions.StockQuantityOfAsync(supply.Id, ct);

        var transaction = new StockTransaction
        {
            SupplyId = supply.Id,
            Type = StockTransactionType.In,
            TransactionDate = transactionDate,
            Quantity = quantity,
            UnitCost = unitCost,
            AverageUnitCostBefore = supply.AverageUnitCost,
            TotalCost = StockCosting.TotalCost(quantity, unitCost),
            Note = note,
            RequestId = requestId,
        };
        supply.AverageUnitCost = StockCosting.AverageAfterReceipt(stock, supply.AverageUnitCost, quantity, unitCost);
        db.StockTransactions.Add(transaction);

        audit.Log(
            AuditActions.StockTransactionStockIn,
            transaction.Id,
            oldValues: null,
            StockOperations.AuditValues(transaction),
            reason: null);

        return transaction;
    }

    public async Task<IReadOnlyList<StockTransactionResponse>> CreateStockInLinesAsync(
        CreateStockTransactionRequest request,
        CancellationToken ct)
    {
        currentUser.EnsureCanManageStock();

        // Validator đã bảo đảm type = In, có ít nhất một dòng, không trùng vật tư.
        var lines = request.Lines!;
        var transactionDate = request.TransactionDate!.Value;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // BR-SUP-13, BR-GEN-12: khóa theo id tăng dần để hai lần nhập cùng lúc, có vật tư chung, không khóa chéo nhau.
        var supplies = new Dictionary<Guid, Supply>();
        foreach (var supplyId in lines.Select(l => l.SupplyId).Order())
        {
            supplies[supplyId] = await ledger.LockSupplyAsync(supplyId, ct);
        }

        // BR-GEN-10: tìm sau khi khóa, mỗi dòng theo request_id riêng; dòng đã lưu lần trước thì trả lại, không tạo thêm.
        var requestIds = lines.Select(l => l.RequestId).ToList();
        var existing = await db.StockTransactions
            .Where(t => requestIds.Contains(t.RequestId))
            .ToDictionaryAsync(t => t.RequestId, ct);

        // Kiểm tra mọi dòng trước khi thêm dòng nào: một dòng lỗi thì không lưu dòng nào.
        for (var i = 0; i < lines.Count; i++)
        {
            if (!existing.ContainsKey(lines[i].RequestId))
            {
                EnsureActive(supplies[lines[i].SupplyId], $"lines[{i}].supplyId");
            }
        }

        var result = new List<StockTransaction>(lines.Count);
        foreach (var line in lines)
        {
            if (existing.TryGetValue(line.RequestId, out var earlier))
            {
                result.Add(earlier);
                continue;
            }

            result.Add(await AddStockInAsync(
                supplies[line.SupplyId],
                line.Quantity,
                line.UnitCost!.Value,
                transactionDate,
                TrimToNull(line.Note),
                line.RequestId,
                ct));
        }

        var created = result.Where(t => !existing.ContainsKey(t.RequestId)).ToList();
        if (created.Count == 0)
        {
            return result.Select(t => StockTransactionResponse.From(t)).ToList();
        }

        // Yêu cầu trùng chạy song song lọt qua bước tìm: giao dịch database đã bị hủy, đọc lại các dòng đã lưu lần trước.
        if (await db.SaveChangesOrFindDuplicateAsync(created[0], ct) is not null)
        {
            var saved = await db.StockTransactions.AsNoTracking()
                .Where(t => requestIds.Contains(t.RequestId))
                .ToDictionaryAsync(t => t.RequestId, ct);
            return lines.Where(l => saved.ContainsKey(l.RequestId)).Select(l => StockTransactionResponse.From(saved[l.RequestId])).ToList();
        }

        await tx.CommitAsync(ct);
        return result.Select(t => StockTransactionResponse.From(t)).ToList();
    }

    private async Task<StockTransactionResponse> StockOutAsync(CreateStockTransactionRequest request, CancellationToken ct)
    {
        // Yêu cầu gửi lại khi mùa vụ đã chốt vẫn phải nhận kết quả lần trước, nên tìm trước cả bước kiểm tra mùa vụ.
        if (await db.StockTransactions.AsNoTracking().FindByRequestIdAsync(request.RequestId, ct) is { } earlier)
        {
            return await ToResponseAsync(earlier, ct);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // BR-GEN-12: khóa seasons rồi supplies. BR-USR-13: quyền Kho được chọn mùa vụ ngoài phân công.
        var seasonId = request.SeasonId!.Value;
        await seasonStateGuard.EnsureOperationAllowedAsync(seasonId, SeasonOperation.StockOut, forUpdate: true, ct);
        var supply = await ledger.LockSupplyAsync(request.SupplyId, ct);

        // Tìm lại sau khi khóa: yêu cầu trùng chạy song song đang chờ khóa phải thấy giao dịch vừa lưu (BR-GEN-10).
        if (await db.StockTransactions.FindByRequestIdAsync(request.RequestId, ct) is { } existing)
        {
            return await ToResponseAsync(existing, ct);
        }

        EnsureActive(supply);

        var transaction = await operations.AddStockOutAsync(
            supply,
            seasonId,
            request.Quantity,
            request.TransactionDate!.Value,
            TrimToNull(request.Note),
            request.RequestId,
            ct);

        return await SaveAsync(transaction, tx.CommitAsync, ct);
    }

    private async Task<StockTransactionResponse> AdjustAsync(CreateStockTransactionRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var supply = await ledger.LockSupplyAsync(request.SupplyId, ct);

        if (await db.StockTransactions.FindByRequestIdAsync(request.RequestId, ct) is { } existing)
        {
            return await ToResponseAsync(existing, ct);
        }

        // BR-GEN-13: vật tư Inactive vẫn điều chỉnh được, để dọn tồn còn lại, nên không kiểm tra trạng thái.
        if (request.Quantity < 0)
        {
            var stock = await db.StockTransactions.StockQuantityOfAsync(supply.Id, ct);
            await ledger.CheckDecreaseAsync(supply, stock, -request.Quantity, "giảm", ct);
        }

        // BR-SUP-09: đơn giá là giá bình quân hiện tại, giá bình quân không đổi; không gắn mùa vụ.
        var reason = request.Reason!.Trim();
        var transaction = new StockTransaction
        {
            SupplyId = supply.Id,
            Type = StockTransactionType.Adjustment,
            TransactionDate = request.TransactionDate!.Value,
            Quantity = request.Quantity,
            UnitCost = supply.AverageUnitCost,
            AverageUnitCostBefore = supply.AverageUnitCost,
            TotalCost = StockCosting.TotalCost(request.Quantity, supply.AverageUnitCost),
            Reason = reason,
            Note = TrimToNull(request.Note),
            RequestId = request.RequestId,
        };
        db.StockTransactions.Add(transaction);

        audit.Log(
            AuditActions.StockTransactionAdjust,
            transaction.Id,
            oldValues: null,
            StockOperations.AuditValues(transaction),
            reason);

        return await SaveAsync(transaction, tx.CommitAsync, ct);
    }

    // Gặp yêu cầu trùng chạy song song thì hàm lưu đã hủy giao dịch database, trả bản ghi đã có và không commit (BR-GEN-10).
    private async Task<StockTransactionResponse> SaveAsync(
        StockTransaction transaction,
        Func<CancellationToken, Task> commitAsync,
        CancellationToken ct)
    {
        if (await db.SaveChangesOrFindDuplicateAsync(transaction, ct) is { } duplicate)
        {
            return await ToResponseAsync(duplicate, ct);
        }

        await commitAsync(ct);
        return await ToResponseAsync(transaction, ct);
    }

    // BR-GEN-13: vật tư ngừng sử dụng không chọn được cho giao dịch mới.
    // Nhập nhiều dòng thì details.field chỉ rõ dòng lỗi (BR-SUP-13).
    private static void EnsureActive(Supply supply, string? field = null)
    {
        if (supply.Status != RecordStatus.Active)
        {
            throw new AppException(
                ErrorCodes.CatalogInactive,
                $"Vật tư {supply.Name} đang ngừng sử dụng.",
                field is null ? null : new { field });
        }
    }

    private async Task<StockTransactionResponse> ToResponseAsync(StockTransaction t, CancellationToken ct)
    {
        var seasonCode = t.SeasonId is { } id
            ? await db.Seasons.Where(s => s.Id == id).Select(s => s.Code).SingleAsync(ct)
            : null;
        return StockTransactionResponse.From(t, seasonCode);
    }

    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
