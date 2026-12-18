using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HouseholdFarm.Api.Data.Configurations;

public class FarmTaskAssignmentConfiguration : IEntityTypeConfiguration<FarmTaskAssignment>
{
    public void Configure(EntityTypeBuilder<FarmTaskAssignment> builder)
    {
        builder.HasOne(a => a.FarmTask).WithMany(t => t.Assignments).HasForeignKey(a => a.FarmTaskId);
        builder.HasOne(a => a.Assignee).WithMany().HasForeignKey(a => a.AssigneeId);
        builder.HasOne(a => a.AssignedBy).WithMany().HasForeignKey(a => a.AssignedById);

        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(50);

        // BR-TSK-14: mỗi công việc có tối đa một lần giao đang mở.
        builder.HasIndex(a => a.FarmTaskId)
            .IsUnique()
            .HasFilter("status IN ('Pending', 'Accepted')")
            .HasDatabaseName("ix_farm_task_assignments_farm_task_id_open");

        builder.HasIndex(a => new { a.FarmTaskId, a.CreatedAt });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "ck_farm_task_assignments_rejected",
                "(status = 'Rejected') = (rejected_at IS NOT NULL) AND (rejected_at IS NULL OR reject_reason IS NOT NULL)");
        });
    }
}
