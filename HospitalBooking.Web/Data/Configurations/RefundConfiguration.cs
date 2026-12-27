using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds", t =>
        {
            t.HasCheckConstraint("CK_Refunds_Amount", "[Amount] > 0");
            t.HasCheckConstraint("CK_Refunds_Percent", "[Percent] >= 0 AND [Percent] <= 100");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Amount).HasColumnType("decimal(18,0)").IsRequired();
        builder.Property(r => r.Reason).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.ProviderRefundId).HasMaxLength(60);
        builder.HasIndex(r => r.ProviderRefundId)
            .IsUnique()
            .HasFilter("[ProviderRefundId] IS NOT NULL");

        builder.HasIndex(r => new { r.PaymentId, r.Reason })
            .IsUnique()
            .HasFilter("[Status] IN ('PENDING','SUCCESS')");

        builder.Property(r => r.Attempts).HasDefaultValue(0);
        builder.Property(r => r.LastError).HasMaxLength(500);

        builder.HasOne(r => r.Payment)
            .WithMany(p => p.Refunds)
            .HasForeignKey(r => r.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.Appointment)
            .WithMany(a => a.Refunds)
            .HasForeignKey(r => r.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
