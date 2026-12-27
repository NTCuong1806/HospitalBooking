using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class TimeSlotConfiguration : IEntityTypeConfiguration<TimeSlot>
{
    public void Configure(EntityTypeBuilder<TimeSlot> builder)
    {
        builder.ToTable("TimeSlots");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.Quota).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.HeldByUserId).HasMaxLength(450);
        builder.Property(s => s.RowVersion).IsRowVersion();

        builder.HasIndex(s => new { s.DoctorId, s.StartAt }).IsUnique();
        builder.HasIndex(s => new { s.RoomId, s.StartAt }).IsUnique();
        builder.HasIndex(s => new { s.DoctorId, s.StartAt, s.Status });

        builder.HasOne(s => s.WorkSchedule)
            .WithMany(w => w.TimeSlots)
            .HasForeignKey(s => s.WorkScheduleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.Doctor)
            .WithMany(d => d.TimeSlots)
            .HasForeignKey(s => s.DoctorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.Room)
            .WithMany(r => r.TimeSlots)
            .HasForeignKey(s => s.RoomId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
