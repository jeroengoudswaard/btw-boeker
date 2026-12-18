using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BtwBoeker.Infrastructure.Database.Migraties
{
    /// <inheritdoc />
    public partial class BtwAangifte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Btwtijdvaksoort",
                table: "Administraties",
                type: "INTEGER",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.CreateTable(
                name: "AangegevenTijdvakken",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Administratie = table.Column<int>(type: "INTEGER", nullable: false),
                    Van = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Soort = table.Column<int>(type: "INTEGER", nullable: false),
                    TeBetalen = table.Column<long>(type: "INTEGER", nullable: false),
                    AangegevenUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AangegevenTijdvakken", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AangegevenTijdvakken_Administratie_Van_Soort",
                table: "AangegevenTijdvakken",
                columns: new[] { "Administratie", "Van", "Soort" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AangegevenTijdvakken");

            migrationBuilder.DropColumn(
                name: "Btwtijdvaksoort",
                table: "Administraties");
        }
    }
}
