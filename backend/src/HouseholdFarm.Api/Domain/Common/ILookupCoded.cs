namespace HouseholdFarm.Api.Domain.Common;

// Bản ghi có mã tra cứu (BR-GEN-15). Mã do hệ thống cấp khi lưu bản ghi mới; service không gán, không sửa.
// ApplicationUser cũng có mã (chỉ với Member, Worker) nhưng không mang interface này vì cột để trống được.
public interface ILookupCoded
{
    string Code { get; set; }
}
