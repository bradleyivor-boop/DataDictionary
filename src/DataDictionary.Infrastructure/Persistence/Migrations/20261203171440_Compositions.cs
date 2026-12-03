using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataDictionary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Compositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ObjectCompositions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParentObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChildObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    MinOccurs = table.Column<int>(type: "int", nullable: false),
                    MaxOccurs = table.Column<int>(type: "int", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObjectCompositions", x => x.Id);
                    table.CheckConstraint("CK_ObjectCompositions_Different", "[ParentObjectId] <> [ChildObjectId]");
                    table.CheckConstraint("CK_ObjectCompositions_Occurs", "[MinOccurs] >= 0 AND ([MaxOccurs] IS NULL OR [MaxOccurs] >= CASE WHEN [MinOccurs] > 1 THEN [MinOccurs] ELSE 1 END)");
                    table.ForeignKey(
                        name: "FK_ObjectCompositions_DictionaryObjects_ChildObjectId",
                        column: x => x.ChildObjectId,
                        principalTable: "DictionaryObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ObjectCompositions_DictionaryObjects_ParentObjectId",
                        column: x => x.ParentObjectId,
                        principalTable: "DictionaryObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ObjectCompositions_ChildObjectId",
                table: "ObjectCompositions",
                column: "ChildObjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ObjectCompositions_ParentObjectId_RoleName",
                table: "ObjectCompositions",
                columns: new[] { "ParentObjectId", "RoleName" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ObjectCompositions");
        }
    }
}
