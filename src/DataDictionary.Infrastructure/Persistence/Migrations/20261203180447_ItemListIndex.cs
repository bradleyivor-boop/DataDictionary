using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataDictionary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemListIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_List",
                table: "DictionaryItemRevisions",
                column: "ItemId",
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "State", "FieldLabel", "DataTypeId", "ClassificationId", "GlossaryTermId", "RetentionScheduleId", "Requirement", "ContainsPii", "SpecialCategory", "IsCriticalDataElement", "RevisionNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DictionaryItemRevisions_List",
                table: "DictionaryItemRevisions");
        }
    }
}
