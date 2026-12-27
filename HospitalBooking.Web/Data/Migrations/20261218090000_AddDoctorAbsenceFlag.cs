using System;
using HospitalBooking.Web.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HospitalBooking.Web.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(BookingDbContext))]
    [Migration("20261218090000_AddDoctorAbsenceFlag")]
    public partial class AddDoctorAbsenceFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DoctorAbsenceFlaggedAt",
                table: "Appointments",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DoctorAbsenceFlaggedAt",
                table: "Appointments");
        }
    }
}
