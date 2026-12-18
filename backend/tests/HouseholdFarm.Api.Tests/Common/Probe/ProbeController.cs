using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Common.Probe;

// Chỉ có trong project test, để thử phần dùng chung (bọc phản hồi, lỗi, kiểm tra dữ liệu, JSON) qua HTTP thật
// mà không phụ thuộc module nghiệp vụ nào.
[ApiController]
[Route("api/probe")]
public sealed class ProbeController(IWarningCollector warnings) : ControllerBase
{
    public const int SampleTotalCount = 57;

    [HttpPost("avatar")]
    public IActionResult Avatar([FromForm] IFormFile? file) => Ok(new { length = file?.Length });

    [HttpPost("evidence")]
    public IActionResult Evidence([FromForm] List<IFormFile> photos) => Ok(new { photos.Count });

    public const string UnexpectedMessage = "Chuỗi kết nối nội bộ không được lộ ra ngoài";

    public static readonly ProbeResponse Sample = new(
        Guid.CreateVersion7(),
        "Thửa sau nhà",
        1500.5m,
        SoilType.Loam,
        new DateOnly(2026, 10, 1),
        new DateTime(2026, 10, 1, 7, 30, 0, DateTimeKind.Utc),
        83921);

    [HttpGet("items/{id:guid}")]
    public ActionResult<ProbeResponse> Get(Guid id) => Sample with { Id = id };

    [HttpGet("items")]
    public ActionResult<PagedResult<ProbeListItem>> List([FromQuery] ProbeQuery query)
    {
        var items = Enumerable.Range((query.Page - 1) * query.PageSize + 1, query.PageSize)
            .Select(n => new ProbeListItem(n))
            .ToList();
        return Ok(new PagedResult<ProbeListItem>(items, query.Page, query.PageSize, SampleTotalCount));
    }

    [HttpPost("items")]
    public ActionResult<ProbeResponse> Create(CreateProbeRequest request) => CreatedAtAction(
        nameof(Get),
        new { id = Sample.Id },
        Sample with { Name = request.Name, AreaM2 = request.AreaM2, SoilType = request.SoilType, StartDate = request.StartDate });

    [HttpDelete("items/{id:guid}")]
    public IActionResult Delete(Guid id) => NoContent();

    [HttpGet("warnings")]
    public ActionResult<ProbeResponse> GetWithWarnings()
    {
        warnings.Add(WarningCodes.LowStock, "Tồn Phân NPK sau khi xuất còn 20 kg, thấp hơn ngưỡng 30 kg.");
        warnings.Add(WarningCodes.NegativeStock, "Tồn Phân NPK sau khi xuất còn -3 kg.");
        return Sample;
    }

    // Người dùng hiện tại sau khi được nạp từ database, và thửa mà Global Query Filter cho thấy với người đó.
    [Authorize]
    [HttpGet("current-user")]
    public async Task<ActionResult<ProbeCurrentUser>> GetCurrentUserAsync(
        [FromServices] ICurrentUser currentUser,
        [FromServices] AppDbContext db,
        CancellationToken ct) => new ProbeCurrentUser(
            currentUser.UserId,
            currentUser.HouseholdId,
            currentUser.Role,
            currentUser.AssignedSeasonIds,
            await db.Plots.Select(p => p.Id).ToListAsync(ct));

    [HttpGet("errors/insufficient-stock")]
    public IActionResult ThrowInsufficientStock() => throw new AppException(
        ErrorCodes.InsufficientStock,
        "Phân NPK chỉ còn 5 kg, không đủ để xuất 8 kg.",
        new { supplyId = Sample.Id, available = 5, requested = 8, unit = Unit.Kilogram });

    [HttpGet("errors/confirmation-required")]
    public IActionResult ThrowConfirmationRequired() => throw new AppException(
        ErrorCodes.ConfirmationRequired,
        "Các công việc chưa làm dưới đây sẽ bị hủy khi chốt mùa vụ.",
        new { items = new[] { new { id = Sample.Id, label = "Tưới nước - 28/09/2026" } } });

    [HttpGet("errors/not-found")]
    public IActionResult ThrowNotFound() => throw AppException.NotFound("vật tư");

    [HttpGet("errors/concurrency")]
    public IActionResult ThrowConcurrency() => throw new DbUpdateConcurrencyException("Bản ghi đã đổi version.");

    [HttpGet("errors/unexpected")]
    public IActionResult ThrowUnexpected() => throw new InvalidOperationException(UnexpectedMessage);
}
