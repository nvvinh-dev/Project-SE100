using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Notifications;

/// <summary>Tạo thông báo trong ứng dụng cho các module khác (FR-NTF-03).</summary>
public interface INotificationService
{
    /// <summary>
    /// Thêm thông báo của một sự kiện vào <c>AppDbContext</c>, chưa lưu: người gọi lưu cùng thao tác trong một giao dịch, thao tác
    /// lỗi thì không có thông báo (BR-NTF-02). Gọi sau khi thao tác đã qua mọi bước kiểm tra, và không gọi khi yêu cầu gửi lại
    /// trả về bản ghi cũ. Trả danh sách người nhận.
    /// </summary>
    Task<IReadOnlyList<Guid>> NotifyAsync(NotificationEvent notification, CancellationToken ct);
}

/// <param name="Message">
/// Câu hiển thị, tối đa 500 ký tự. Không chứa giá, tiền, tồn kho, số điện thoại, lý do riêng tư (BR-NTF-02).
/// </param>
/// <param name="DedupKey">
/// Khóa chống lặp (BR-NTF-04), ví dụ <c>LowStock:&lt;supply_id&gt;:&lt;stock_transaction_id&gt;</c>. Người đã có thông báo cùng khóa
/// (kể cả đã đọc) thì không tạo lại; đã xóa thì tạo lại được.
/// </param>
public sealed record NotificationEvent(
    NotificationType Type,
    Guid? TargetId,
    string Message,
    NotificationAudience Audience,
    string? DedupKey = null);
