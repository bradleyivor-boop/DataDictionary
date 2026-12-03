using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataDictionary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Objects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DictionaryObjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DomainId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LifecycleStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    LastReviewedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DictionaryObjects", x => x.Id);
                    table.CheckConstraint("CK_DictionaryObjects_LifecycleStatus", "[LifecycleStatus] IN ('Active', 'Deprecated', 'Retired')");
                    table.ForeignKey(
                        name: "FK_DictionaryObjects_DataDomains_DomainId",
                        column: x => x.DomainId,
                        principalTable: "DataDomains",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DictionaryObjectRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionNumber = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    VersionLabel = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ChangeSummary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ObjectType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    BusinessDefinition = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SystemOfRecord = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    GoldenRecordPlatformId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RetentionScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewFrequencyMonths = table.Column<int>(type: "int", nullable: true),
                    ApprovedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ApprovedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    SupersededUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DictionaryObjectRevisions", x => x.Id);
                    table.CheckConstraint("CK_DictionaryObjectRevisions_Number", "[RevisionNumber] >= 1");
                    table.CheckConstraint("CK_DictionaryObjectRevisions_ObjectType", "[ObjectType] IN ('MasterData', 'Transactional', 'Canonical')");
                    table.CheckConstraint("CK_DictionaryObjectRevisions_Review", "[ReviewFrequencyMonths] IS NULL OR [ReviewFrequencyMonths] BETWEEN 1 AND 60");
                    table.CheckConstraint("CK_DictionaryObjectRevisions_State", "[State] IN ('Draft', 'Proposed', 'Approved', 'Superseded')");
                    table.ForeignKey(
                        name: "FK_DictionaryObjectRevisions_DictionaryObjects_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "DictionaryObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DictionaryObjectRevisions_Platforms_GoldenRecordPlatformId",
                        column: x => x.GoldenRecordPlatformId,
                        principalTable: "Platforms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DictionaryObjectRevisions_RetentionSchedules_RetentionScheduleId",
                        column: x => x.RetentionScheduleId,
                        principalTable: "RetentionSchedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ObjectOwnerships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PrincipalType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PrincipalId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObjectOwnerships", x => x.Id);
                    table.CheckConstraint("CK_ObjectOwnerships_Principal", "([PrincipalType] = 'External' AND [Email] IS NOT NULL AND [DisplayName] IS NOT NULL) OR ([PrincipalType] <> 'External' AND [PrincipalId] IS NOT NULL)");
                    table.CheckConstraint("CK_ObjectOwnerships_PrincipalType", "[PrincipalType] IN ('User', 'Group', 'External')");
                    table.CheckConstraint("CK_ObjectOwnerships_Role", "[Role] IN ('Owner', 'Steward', 'Custodian', 'Stakeholder')");
                    table.ForeignKey(
                        name: "FK_ObjectOwnerships_DictionaryObjects_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "DictionaryObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryObjectRevisions_GoldenRecordPlatformId",
                table: "DictionaryObjectRevisions",
                column: "GoldenRecordPlatformId");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryObjectRevisions_ObjectId_RevisionNumber",
                table: "DictionaryObjectRevisions",
                columns: new[] { "ObjectId", "RevisionNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryObjectRevisions_RetentionScheduleId",
                table: "DictionaryObjectRevisions",
                column: "RetentionScheduleId");

            migrationBuilder.CreateIndex(
                name: "UX_DictionaryObjectRevisions_Current",
                table: "DictionaryObjectRevisions",
                column: "ObjectId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [State] = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "UX_DictionaryObjectRevisions_Working",
                table: "DictionaryObjectRevisions",
                column: "ObjectId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [State] IN ('Draft', 'Proposed')");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryObjects_DomainId",
                table: "DictionaryObjects",
                column: "DomainId");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryObjects_Name",
                table: "DictionaryObjects",
                column: "Name",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ObjectOwnerships_ObjectId_Role_PrincipalType_PrincipalId_Email",
                table: "ObjectOwnerships",
                columns: new[] { "ObjectId", "Role", "PrincipalType", "PrincipalId", "Email" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DictionaryObjectRevisions");

            migrationBuilder.DropTable(
                name: "ObjectOwnerships");

            migrationBuilder.DropTable(
                name: "DictionaryObjects");
        }
    }
}
