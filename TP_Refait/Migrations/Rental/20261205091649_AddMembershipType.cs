using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TP_Refait.Migrations.Rental
{
    /// <inheritdoc />
    public partial class AddMembershipType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Email",
                schema: "rental",
                table: "Customers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MembershipTypeId",
                schema: "rental",
                table: "Customers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "MembershipTypes",
                schema: "rental",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    DiscountPercent = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipTypes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_CustomerId",
                schema: "rental",
                table: "Rentals",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_MembershipTypeId",
                schema: "rental",
                table: "Customers",
                column: "MembershipTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_MembershipTypes_MembershipTypeId",
                schema: "rental",
                table: "Customers",
                column: "MembershipTypeId",
                principalSchema: "rental",
                principalTable: "MembershipTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Rentals_Customers_CustomerId",
                schema: "rental",
                table: "Rentals",
                column: "CustomerId",
                principalSchema: "rental",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_MembershipTypes_MembershipTypeId",
                schema: "rental",
                table: "Customers");

            migrationBuilder.DropForeignKey(
                name: "FK_Rentals_Customers_CustomerId",
                schema: "rental",
                table: "Rentals");

            migrationBuilder.DropTable(
                name: "MembershipTypes",
                schema: "rental");

            migrationBuilder.DropIndex(
                name: "IX_Rentals_CustomerId",
                schema: "rental",
                table: "Rentals");

            migrationBuilder.DropIndex(
                name: "IX_Customers_MembershipTypeId",
                schema: "rental",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Email",
                schema: "rental",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "MembershipTypeId",
                schema: "rental",
                table: "Customers");
        }
    }
}
