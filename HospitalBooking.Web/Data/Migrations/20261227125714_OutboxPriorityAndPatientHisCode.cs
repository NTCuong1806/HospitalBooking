using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HospitalBooking.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutboxPriorityAndPatientHisCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Status_NextAttemptAt",
                table: "OutboxMessages");

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "OutboxMessages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Tin nhắc lịch đang chờ từ trước khi có cột Priority cũng phải xếp sau tin xác nhận
            migrationBuilder.Sql(
                "UPDATE OutboxMessages SET Priority = 1 WHERE Status = 'PENDING' AND Type = 'SMS' AND Payload LIKE '%\"REMINDER\"%'");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_HisPatientCode",
                table: "Patients",
                column: "HisPatientCode",
                unique: true,
                filter: "[HisPatientCode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_Priority_Id",
                table: "OutboxMessages",
                columns: new[] { "Status", "Priority", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Patients_HisPatientCode",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_Status_Priority_Id",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "OutboxMessages");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_NextAttemptAt",
                table: "OutboxMessages",
                columns: new[] { "Status", "NextAttemptAt" });
        }
    }
}
