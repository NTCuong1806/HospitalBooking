using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", t =>
            t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0"));

        builder.HasKey(p => p.Id);
        builder.Property(p => p.OrderCode).HasMaxLength(40).IsRequired();
        builder.HasIndex(p => p.OrderCode).IsUnique();
        builder.Property(p => p.Amount).HasColumnType("decimal(18,0)").IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.ProviderTxnId).HasMaxLength(60);
        builder.HasIndex(p => p.ProviderTxnId)
            .IsUnique()
            .HasFilter("[ProviderTxnId] IS NOT NULL");

        builder.HasOne(p => p.Appointment)
            .WithMany(a => a.Payments)
            .HasForeignKey(p => p.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
