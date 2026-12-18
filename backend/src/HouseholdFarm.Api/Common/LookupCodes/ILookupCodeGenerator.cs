using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Common.LookupCodes;

/// <summary>
/// Cấp số thứ tự cho mã tra cứu (BR-GEN-15) bằng một lệnh tăng nguyên tử trên <c>lookup_code_counters</c>, trong giao dịch
/// database đang mở của <paramref name="context"/>. Giao dịch bị hủy thì số đã lấy cũng bị hủy theo; không bao giờ cấp trùng.
/// </summary>
/// <remarks>
/// Service không gọi trực tiếp: <see cref="LookupCodeInterceptor"/> gọi khi lưu bản ghi mới, để mọi luồng tạo
/// (service, công việc lặp, xuất kho từ công việc, thanh toán đầu, công cụ AI, dữ liệu mẫu, tạo tài khoản) đều có mã.
/// </remarks>
public interface ILookupCodeGenerator
{
    /// <summary><paramref name="count"/> mã liên tiếp cho <c>(hộ, tiền tố, ngày)</c>, theo thứ tự tăng dần.</summary>
    Task<IReadOnlyList<string>> NextAsync(
        DbContext context, Guid householdId, string prefix, DateOnly dateKey, int count, CancellationToken ct);

    /// <inheritdoc cref="NextAsync"/>
    IReadOnlyList<string> Next(DbContext context, Guid householdId, string prefix, DateOnly dateKey, int count);
}
