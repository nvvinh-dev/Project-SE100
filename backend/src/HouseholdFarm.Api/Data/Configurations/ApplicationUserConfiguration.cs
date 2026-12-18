using HouseholdFarm.Api.Common.LookupCodes;
using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HouseholdFarm.Api.Data.Configurations;

// Chỉ cấu hình cột tùy biến; cột có sẵn của Identity giữ cấu hình gốc.
public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.FullName).HasMaxLength(200);
        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(50);
        builder.Property(u => u.AvatarObjectKey).HasMaxLength(300);
        builder.Property(u => u.Version).IsRowVersion();
        builder.Property(u => u.Code).HasMaxLength(LookupCode.MaxLength);

        // Chỉ mục mã tra cứu bỏ qua tài khoản chưa có mã nên không thay thế được chỉ mục theo hộ.
        builder.HasIndex(u => u.HouseholdId);

        // BR-GEN-15: mã tra cứu duy nhất trong hộ; Owner, SystemAdmin không có mã nên chỉ xét dòng có mã.
        builder.HasIndex(u => new { u.HouseholdId, u.Code }).IsUnique().HasFilter("code IS NOT NULL");

        builder.HasOne(u => u.Household).WithMany().HasForeignKey(u => u.HouseholdId);

        builder.ToTable(t =>
        {
            // Quản trị hệ thống là tài khoản duy nhất không thuộc hộ nào.
            t.HasCheckConstraint("ck_asp_net_users_role_household", "(role = 'SystemAdmin') = (household_id IS NULL)");
            // BR-USR-09: quyền bổ sung chỉ bật được cho Thành viên hộ.
            t.HasCheckConstraint(
                "ck_asp_net_users_extra_permissions_member_only",
                "role = 'Member' OR NOT (can_manage_stock OR can_manage_finance OR can_close_season)");
        });
    }
}
