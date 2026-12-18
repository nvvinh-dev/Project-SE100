using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace HouseholdFarm.Api.Common.LookupCodes;

public sealed class LookupCodeGenerator : ILookupCodeGenerator
{
    // Một câu lệnh vừa tạo dòng đếm (lần đầu trong ngày) vừa tăng và trả số mới: hai giao dịch cùng lúc xếp hàng trên khóa dòng
    // của PostgreSQL thay vì cùng đọc một số rồi cộng một. Dòng đếm bị khóa tới hết giao dịch, nên giao dịch sau nhận số kế tiếp.
    private const string IncrementSql = """
        INSERT INTO lookup_code_counters (household_id, prefix, date_key, last_number)
        VALUES (@householdId, @prefix, @dateKey, @count)
        ON CONFLICT (household_id, prefix, date_key)
        DO UPDATE SET last_number = lookup_code_counters.last_number + EXCLUDED.last_number
        RETURNING last_number
        """;

    public async Task<IReadOnlyList<string>> NextAsync(
        DbContext context, Guid householdId, string prefix, DateOnly dateKey, int count, CancellationToken ct)
    {
        await using var command = CreateCommand(context, householdId, prefix, dateKey, count);
        var last = (int)(await command.ExecuteScalarAsync(ct))!;
        return Codes(prefix, dateKey, last, count);
    }

    public IReadOnlyList<string> Next(DbContext context, Guid householdId, string prefix, DateOnly dateKey, int count)
    {
        using var command = CreateCommand(context, householdId, prefix, dateKey, count);
        var last = (int)command.ExecuteScalar()!;
        return Codes(prefix, dateKey, last, count);
    }

    private static DbCommand CreateCommand(DbContext context, Guid householdId, string prefix, DateOnly dateKey, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        // BR-GEN-15: số chỉ được lấy trong giao dịch tạo bản ghi, để giao dịch hủy thì số cũng hủy theo.
        var transaction = context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Cấp mã tra cứu cần một giao dịch database đang mở.");

        var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = IncrementSql;
        command.Parameters.Add(new NpgsqlParameter("householdId", householdId));
        command.Parameters.Add(new NpgsqlParameter("prefix", prefix));
        command.Parameters.Add(new NpgsqlParameter("dateKey", dateKey));
        command.Parameters.Add(new NpgsqlParameter("count", count));
        return command;
    }

    private static string[] Codes(string prefix, DateOnly dateKey, int last, int count) =>
        Enumerable.Range(last - count + 1, count).Select(n => LookupCode.Format(prefix, dateKey, n)).ToArray();
}
