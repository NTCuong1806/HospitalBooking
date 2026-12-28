using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HospitalBooking.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PatientProfileComplete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsProfileComplete",
                table: "Patients",
                type: "bit",
                nullable: false,
                defaultValue: true);

            // Hồ sơ tự sinh khi đăng ký và chưa sửa lần nào: giới tính "Khác", ngày sinh đúng bằng ngày đăng ký lùi 25 năm
            migrationBuilder.Sql(@"
                UPDATE p SET IsProfileComplete = 0
                FROM Patients p JOIN AspNetUsers u ON u.Id = p.UserId
                WHERE p.Gender = 'O' AND p.DateOfBirth = CAST(DATEADD(year, -25, DATEADD(hour, 7, u.CreatedAt)) AS date)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsProfileComplete",
                table: "Patients");
        }
    }
}
