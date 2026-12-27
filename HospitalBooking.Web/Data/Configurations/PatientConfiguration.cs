using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.ToTable("Patients");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.UserId).HasMaxLength(450);
        builder.Property(p => p.FullName).HasMaxLength(100).IsRequired();
        builder.Property(p => p.Gender).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(p => p.Phone).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Email).HasMaxLength(150);
        builder.Property(p => p.NationalIdEncrypted).HasMaxLength(400);
        builder.Property(p => p.InsuranceNo).HasMaxLength(20);
        builder.Property(p => p.HisPatientCode).HasMaxLength(30);
        builder.HasIndex(p => p.HisPatientCode)
            .IsUnique()
            .HasFilter("[HisPatientCode] IS NOT NULL");

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
