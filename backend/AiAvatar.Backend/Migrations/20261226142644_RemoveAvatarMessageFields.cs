using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiAvatar.Backend.Migrations;

/// <inheritdoc />
public partial class _20261226142644_RemoveAvatarMessageFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The model already omits these columns. Use native SQLite DDL to keep Messages and its dependents in place.
        migrationBuilder.Sql("""
            ALTER TABLE "Messages" DROP COLUMN "Language";
            ALTER TABLE "Messages" DROP COLUMN "Emotion";
            ALTER TABLE "Messages" DROP COLUMN "EmotionIntensity";
            ALTER TABLE "Messages" DROP COLUMN "Gesture";
            ALTER TABLE "Messages" DROP COLUMN "GestureIntensity";
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Restoring the schema cannot recover the deleted values.
        migrationBuilder.AddColumn<string>("Language", "Messages", type: "TEXT", maxLength: 16, nullable: true);
        migrationBuilder.AddColumn<string>("Emotion", "Messages", type: "TEXT", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<double>("EmotionIntensity", "Messages", type: "REAL", nullable: true);
        migrationBuilder.AddColumn<string>("Gesture", "Messages", type: "TEXT", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<double>("GestureIntensity", "Messages", type: "REAL", nullable: true);
    }
}
