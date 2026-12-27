using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(o => o.Id);
        builder.HasIndex(o => o.MessageId).IsUnique();
        builder.Property(o => o.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(o => o.Priority).HasDefaultValue(0);
        builder.Property(o => o.Attempts).HasDefaultValue(0);
        builder.Property(o => o.LastError).HasMaxLength(500);
        // Khớp với ORDER BY Priority, Id của OutboxDispatcher để lấy lô kế tiếp mà không phải sắp xếp
        builder.HasIndex(o => new { o.Status, o.Priority, o.Id });
    }
}
