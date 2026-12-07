using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetFoyer.Data.Migrations
{
    /// <inheritdoc />
    public partial class Accounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Account",
                table: "RecurringExpenses",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsHousehold",
                table: "RecurringExpenses",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Account",
                table: "ExceptionalExpenses",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsHousehold",
                table: "ExceptionalExpenses",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "Extra",
                table: "Contributions",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "AccountOpenings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Account = table.Column<int>(type: "INTEGER", nullable: false),
                    Month = table.Column<string>(type: "TEXT", nullable: false),
                    Balance = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountOpenings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountOpenings_Account",
                table: "AccountOpenings",
                column: "Account",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountOpenings");

            migrationBuilder.DropColumn(
                name: "Account",
                table: "RecurringExpenses");

            migrationBuilder.DropColumn(
                name: "IsHousehold",
                table: "RecurringExpenses");

            migrationBuilder.DropColumn(
                name: "Account",
                table: "ExceptionalExpenses");

            migrationBuilder.DropColumn(
                name: "IsHousehold",
                table: "ExceptionalExpenses");

            migrationBuilder.DropColumn(
                name: "Extra",
                table: "Contributions");
        }
    }
}
