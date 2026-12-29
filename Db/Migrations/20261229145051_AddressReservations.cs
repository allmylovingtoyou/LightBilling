using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Db.Migrations;

/// <inheritdoc />
public partial class _20261229145051_AddressReservations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Reservation",
            table: "WhiteAddresses",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Reservation",
            table: "GreyAddresses",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Reservation",
            table: "WhiteAddresses");

        migrationBuilder.DropColumn(
            name: "Reservation",
            table: "GreyAddresses");
    }
}
