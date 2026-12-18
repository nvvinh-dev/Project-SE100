using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HouseholdFarm.Api.Data.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public const int MessageMaxLength = 500;

    public const int DedupKeyMaxLength = 200;

    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasOne(n => n.Recipient).WithMany().HasForeignKey(n => n.RecipientId);
        builder.HasOne(n => n.Actor).WithMany().HasForeignKey(n => n.ActorId);

        builder.Property(n => n.Type).HasConversion<string>().HasMaxLength(50);
        builder.Property(n => n.Message).HasMaxLength(MessageMaxLength);
        builder.Property(n => n.DedupKey).HasMaxLength(DedupKeyMaxLength);

        // BR-NTF-04: trùng khóa chống lặp của cùng người nhận thì không tạo lại.
        builder.HasIndex(n => new { n.RecipientId, n.DedupKey })
            .IsUnique()
            .HasFilter("dedup_key IS NOT NULL");

        builder.HasIndex(n => new { n.RecipientId, n.CreatedAt });

        // Đếm chưa đọc mỗi 45 giây (BR-NTF-06).
        builder.HasIndex(n => n.RecipientId)
            .HasDatabaseName("ix_notifications_recipient_id_unread")
            .HasFilter("read_at IS NULL");
    }
}
