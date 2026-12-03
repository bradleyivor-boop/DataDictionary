using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataDictionary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemPlatform : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PlatformId",
                table: "DictionaryItemRevisions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_PlatformId",
                table: "DictionaryItemRevisions",
                column: "PlatformId");

            migrationBuilder.AddForeignKey(
                name: "FK_DictionaryItemRevisions_Platforms_PlatformId",
                table: "DictionaryItemRevisions",
                column: "PlatformId",
                principalTable: "Platforms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DictionaryItemRevisions_Platforms_PlatformId",
                table: "DictionaryItemRevisions");

            migrationBuilder.DropIndex(
                name: "IX_DictionaryItemRevisions_PlatformId",
                table: "DictionaryItemRevisions");

            migrationBuilder.DropColumn(
                name: "PlatformId",
                table: "DictionaryItemRevisions");
        }
    }
}
