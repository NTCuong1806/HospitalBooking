using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class WorkScheduleConfiguration : IEntityTypeConfiguration<WorkSchedule>
{
    public void Configure(EntityTypeBuilder<WorkSchedule> builder)
    {
        builder.ToTable("WorkSchedules", t =>
        {
            t.HasCheckConstraint("CK_WorkSchedules_Time", "[EndTime] > [StartTime]");
            t.HasCheckConstraint("CK_WorkSchedules_SlotMinutes", "[SlotMinutes] >= 10 AND [SlotMinutes] <= 60");
        });

        builder.HasKey(w => w.Id);
        builder.Property(w => w.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(w => new { w.DoctorId, w.WorkDate, w.StartTime }).IsUnique();

        builder.HasOne(w => w.Doctor)
            .WithMany(d => d.WorkSchedules)
            .HasForeignKey(w => w.DoctorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(w => w.Room)
            .WithMany(r => r.WorkSchedules)
            .HasForeignKey(w => w.RoomId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
