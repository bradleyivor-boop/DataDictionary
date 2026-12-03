using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataDictionary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Items : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DictionaryItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FieldName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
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
                    table.PrimaryKey("PK_DictionaryItems", x => x.Id);
                    table.CheckConstraint("CK_DictionaryItems_LifecycleStatus", "[LifecycleStatus] IN ('Active', 'Deprecated', 'Retired')");
                    table.ForeignKey(
                        name: "FK_DictionaryItems_DictionaryObjects_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "DictionaryObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DictionaryItemRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionNumber = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ChangeSummary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ApprovedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ApprovedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    SupersededUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    FieldLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CanonicalName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    GlossaryTermId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FieldDescription = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ObjectTabOrSection = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DataTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UnmappedTypeText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsoDefinitionFieldType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FieldLength = table.Column<int>(type: "int", nullable: true),
                    Precision = table.Column<int>(type: "int", nullable: true),
                    DecimalSpaces = table.Column<int>(type: "int", nullable: true),
                    MinValue = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    MaxValue = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UnitOfMeasure = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DefaultFormatting = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DefaultValue = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CalculationOrFormula = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Requirement = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IsNullable = table.Column<bool>(type: "bit", nullable: false),
                    IsUnique = table.Column<bool>(type: "bit", nullable: false),
                    IsKey = table.Column<bool>(type: "bit", nullable: false),
                    IsCriticalDataElement = table.Column<bool>(type: "bit", nullable: false),
                    Pattern = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PatternDialect = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ExampleValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ApplicationHelpDescription = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    BusinessPurpose = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DataDependency = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ExternalIdentifier = table.Column<bool>(type: "bit", nullable: false),
                    ExternalIdUnique = table.Column<bool>(type: "bit", nullable: false),
                    MinOccurs = table.Column<int>(type: "int", nullable: false),
                    MaxOccurs = table.Column<int>(type: "int", nullable: true),
                    ClassificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProtectionTreatment = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ContainsPii = table.Column<bool>(type: "bit", nullable: false),
                    PiiCategory = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SpecialCategory = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SpecialCategoryApprovalRef = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    MaskingRule = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RetentionScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewFrequencyMonths = table.Column<int>(type: "int", nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    VersionLabel = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ModifiedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DictionaryItemRevisions", x => x.Id);
                    table.CheckConstraint("CK_DictionaryItemRevisions_ExternalId", "[ExternalIdentifier] = 1 OR [ExternalIdUnique] = 0");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Length", "[FieldLength] IS NULL OR [FieldLength] >= 1");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Mandatory", "[Requirement] <> 'Mandatory' OR ([IsNullable] = 0 AND [MinOccurs] >= 1)");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Masking", "([ContainsPii] = 0 AND [ProtectionTreatment] = 'None') OR [MaskingRule] IS NOT NULL");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Number", "[RevisionNumber] >= 1");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Occurs", "[MinOccurs] >= 0 AND ([MaxOccurs] IS NULL OR [MaxOccurs] >= CASE WHEN [MinOccurs] > 1 THEN [MinOccurs] ELSE 1 END)");
                    table.CheckConstraint("CK_DictionaryItemRevisions_PatternDialect", "[PatternDialect] IN ('Ecma', 'DotNet', 'Sql', 'Other')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Pii", "[ContainsPii] = 1 OR ([PiiCategory] = 'None' AND [SpecialCategory] = 'None')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_PiiCategory", "[ContainsPii] = 0 OR [PiiCategory] <> 'None' OR [SpecialCategory] <> 'None'");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Precision", "[Precision] IS NULL OR [Precision] BETWEEN 1 AND 38");
                    table.CheckConstraint("CK_DictionaryItemRevisions_ProtectionTreatment", "[ProtectionTreatment] IN ('None', 'Masked', 'Tokenised', 'Encrypted', 'Hashed')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Requirement", "[Requirement] IN ('Optional', 'Mandatory', 'Suppressed')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Review", "[ReviewFrequencyMonths] IS NULL OR [ReviewFrequencyMonths] BETWEEN 1 AND 60");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Scale", "[DecimalSpaces] IS NULL OR ([Precision] IS NOT NULL AND [DecimalSpaces] BETWEEN 0 AND [Precision])");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Special", "[SpecialCategory] = 'None' OR [ContainsPii] = 1");
                    table.CheckConstraint("CK_DictionaryItemRevisions_SpecialCategory", "[SpecialCategory] IN ('None', 'Health', 'Biometric', 'Genetic', 'RacialOrEthnicOrigin', 'PoliticalOpinion', 'ReligiousOrPhilosophicalBelief', 'TradeUnionMembership', 'SexLifeOrOrientation', 'CriminalOffence')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_State", "[State] IN ('Draft', 'Proposed', 'Approved', 'Superseded')");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Suppressed", "[Requirement] <> 'Suppressed' OR ([IsNullable] = 1 AND [MinOccurs] = 0)");
                    table.CheckConstraint("CK_DictionaryItemRevisions_Type", "[DataTypeId] IS NOT NULL OR [UnmappedTypeText] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_DictionaryItemRevisions_ClassificationLevels_ClassificationId",
                        column: x => x.ClassificationId,
                        principalTable: "ClassificationLevels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DictionaryItemRevisions_DataTypes_DataTypeId",
                        column: x => x.DataTypeId,
                        principalTable: "DataTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DictionaryItemRevisions_DictionaryItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "DictionaryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DictionaryItemRevisions_GlossaryTerms_GlossaryTermId",
                        column: x => x.GlossaryTermId,
                        principalTable: "GlossaryTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DictionaryItemRevisions_RetentionSchedules_RetentionScheduleId",
                        column: x => x.RetentionScheduleId,
                        principalTable: "RetentionSchedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_ClassificationId",
                table: "DictionaryItemRevisions",
                column: "ClassificationId");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_DataTypeId",
                table: "DictionaryItemRevisions",
                column: "DataTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_GlossaryTermId",
                table: "DictionaryItemRevisions",
                column: "GlossaryTermId");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_ItemId_RevisionNumber",
                table: "DictionaryItemRevisions",
                columns: new[] { "ItemId", "RevisionNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItemRevisions_RetentionScheduleId",
                table: "DictionaryItemRevisions",
                column: "RetentionScheduleId");

            migrationBuilder.CreateIndex(
                name: "UX_DictionaryItemRevisions_Current",
                table: "DictionaryItemRevisions",
                column: "ItemId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [State] = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "UX_DictionaryItemRevisions_Working",
                table: "DictionaryItemRevisions",
                column: "ItemId",
                unique: true,
                filter: "[IsDeleted] = 0 AND [State] IN ('Draft', 'Proposed')");

            migrationBuilder.CreateIndex(
                name: "IX_DictionaryItems_ObjectId_FieldName",
                table: "DictionaryItems",
                columns: new[] { "ObjectId", "FieldName" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DictionaryItemRevisions");

            migrationBuilder.DropTable(
                name: "DictionaryItems");
        }
    }
}
