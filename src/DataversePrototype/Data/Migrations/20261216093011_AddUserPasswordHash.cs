using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataversePrototype.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserPasswordHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "mnt_PasswordHash",
                table: "mnt_User",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "mnt_PasswordHash",
                table: "mnt_User");
        }
    }
}
