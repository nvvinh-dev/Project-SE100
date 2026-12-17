using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HouseholdFarm.Api.Data.Configurations;

public class FarmTaskAssignmentPhotoConfiguration : IEntityTypeConfiguration<FarmTaskAssignmentPhoto>
{
    public void Configure(EntityTypeBuilder<FarmTaskAssignmentPhoto> builder)
    {
        builder.HasOne(p => p.Assignment).WithMany(a => a.Photos).HasForeignKey(p => p.AssignmentId);

        builder.Property(p => p.ObjectKey).HasMaxLength(300);
        builder.Property(p => p.ContentType).HasMaxLength(50);

        builder.HasIndex(p => p.ObjectKey).IsUnique();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_farm_task_assignment_photos_size_bytes", "size_bytes > 0");
        });
    }
}
