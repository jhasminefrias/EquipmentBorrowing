using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EquipmentBorrowing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNormalizedUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_Students_StudentNumber_Normalized"
                ON "Students" (LOWER(BTRIM("StudentNumber")));
                """);

            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_Equipment_AssetTag_Normalized"
                ON "Equipment" (LOWER(BTRIM("AssetTag")));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Students_StudentNumber_Normalized";""");
            migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Equipment_AssetTag_Normalized";""");
        }
    }
}
