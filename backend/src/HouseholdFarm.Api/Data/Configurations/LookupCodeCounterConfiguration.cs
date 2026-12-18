using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HouseholdFarm.Api.Data.Configurations;

public class LookupCodeCounterConfiguration : IEntityTypeConfiguration<LookupCodeCounter>
{
    public void Configure(EntityTypeBuilder<LookupCodeCounter> builder)
    {
        // Khóa ghép thay cho id: mỗi (hộ, tiền tố, ngày) đúng một dòng để lệnh tăng nguyên tử dùng ON CONFLICT.
        builder.HasKey(c => new { c.HouseholdId, c.Prefix, c.DateKey });
        builder.Property(c => c.Prefix).HasMaxLength(2);

        builder.ToTable(t => t.HasCheckConstraint("ck_lookup_code_counters_last_number", "last_number > 0"));
    }
}
