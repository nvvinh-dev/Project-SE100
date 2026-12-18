using HouseholdFarm.Api.Domain.Common;

namespace HouseholdFarm.Api.Domain.Entities;

// BR-GEN-15: số thứ tự lớn nhất đã cấp cho mỗi (hộ, tiền tố, ngày tạo theo giờ Việt Nam).
// Chỉ bộ cấp mã ghi bảng này, bằng lệnh tăng nguyên tử; không hiển thị cho người dùng.
public class LookupCodeCounter : IHouseholdOwned
{
    public Guid HouseholdId { get; set; }

    public string Prefix { get; set; } = string.Empty;

    public DateOnly DateKey { get; set; }

    public int LastNumber { get; set; }
}
