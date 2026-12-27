using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> builder)
    {
        builder.ToTable("Doctors");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.FullName).HasMaxLength(100).IsRequired();
        builder.Property(d => d.Title).HasMaxLength(50);
        builder.Property(d => d.Phone).HasMaxLength(20);
        builder.Property(d => d.Email).HasMaxLength(150);
        builder.Property(d => d.HisDoctorCode).HasMaxLength(30);
        builder.HasIndex(d => d.HisDoctorCode)
            .IsUnique()
            .HasFilter("[HisDoctorCode] IS NOT NULL");
        builder.Property(d => d.UserId).HasMaxLength(450);
        builder.Property(d => d.IsActive).HasDefaultValue(true);

        builder.HasOne(d => d.Specialty)
            .WithMany(s => s.Doctors)
            .HasForeignKey(d => d.SpecialtyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.User)
            .WithMany()
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
