using HospitalBooking.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalBooking.Web.Data.Configurations;

public class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.ToTable("Specialties", t =>
            t.HasCheckConstraint("CK_Specialties_ConsultationFee", "[ConsultationFee] >= 0"));

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.Name).IsUnique();
        builder.Property(s => s.Description).HasMaxLength(500);
        builder.Property(s => s.ConsultationFee).HasColumnType("decimal(18,0)").IsRequired();
        builder.Property(s => s.IsActive).HasDefaultValue(true);
    }
}
