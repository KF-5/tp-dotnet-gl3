using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TP_Refait.Migrations.Catalog
{
    /// <inheritdoc />
    public partial class AddIsAvailableToMovie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // CORRECTION MANUELLE (voir docs/TP2.md) : EF a généré "defaultValue: false".
            // Les films déjà en base seraient alors marqués non disponibles, alors que le
            // modèle déclare IsAvailable = true par défaut. On remplace par true.
            migrationBuilder.AddColumn<bool>(
                name: "IsAvailable",
                table: "Movies",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsAvailable",
                table: "Movies");
        }
    }
}
