using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("Appointments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Code).HasMaxLength(20).IsRequired();
        builder.HasIndex(a => a.Code).IsUnique();

        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.Channel).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.CancelSource).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Reason).HasMaxLength(500);
        builder.Property(a => a.CreatedByUserId).HasMaxLength(450);
        builder.Property(a => a.CancelReason).HasMaxLength(300);
        builder.Property(a => a.RowVersion).IsRowVersion();
        builder.Property(a => a.RescheduleCount).HasDefaultValue(0);

        // Chốt chặn cuối cùng chống trùng lịch ở tầng CSDL
        builder.HasIndex(a => a.TimeSlotId)
            .IsUnique()
            .HasFilter("[Status] IN ('SLOT_HELD','CONFIRMED')");

        builder.HasOne(a => a.Patient)
            .WithMany(p => p.Appointments)
            .HasForeignKey(a => a.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.TimeSlot)
            .WithMany(s => s.Appointments)
            .HasForeignKey(a => a.TimeSlotId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.RescheduledFrom)
            .WithMany()
            .HasForeignKey(a => a.RescheduledFromId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
