using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiAvatar.Backend.Migrations;

/// <inheritdoc />
public partial class _20261220082201_ChatProductActions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ProductActionJson",
            table: "Messages",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ProductActionJson",
            table: "Messages");
    }
}
