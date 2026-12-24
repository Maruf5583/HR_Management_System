using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hrms.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Assets_Category",
                table: "Assets");

            migrationBuilder.CreateTable(
                name: "AssetCategories",
                columns: table => new
                {
                    AssetCategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Name = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequiresSerialNumber = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetCategories", x => x.AssetCategoryId);
                });

            migrationBuilder.CreateIndex(
                name: "UQ_AssetCategories_Name",
                table: "AssetCategories",
                column: "Name",
                unique: true);

            // The former fixed list, plus Router, plus anything already stored on an asset
            migrationBuilder.Sql(@"
INSERT INTO [AssetCategories] ([Name], [RequiresSerialNumber])
VALUES (N'Laptop', 1), (N'Monitor', 1), (N'Phone', 1), (N'Router', 1), (N'SIM', 0), (N'IDCard', 0), (N'Other', 0);

INSERT INTO [AssetCategories] ([Name], [RequiresSerialNumber])
SELECT DISTINCT a.[Category], 0 FROM [Assets] a
WHERE NOT EXISTS (SELECT 1 FROM [AssetCategories] c WHERE c.[Name] = a.[Category]);");

            // Renaming a category renames it on its assets; a category in use cannot be deleted
            migrationBuilder.Sql(@"
ALTER TABLE [Assets] ADD CONSTRAINT [FK_Assets_AssetCategories]
    FOREIGN KEY ([Category]) REFERENCES [AssetCategories] ([Name]) ON UPDATE CASCADE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_AssetCategories",
                table: "Assets");

            // Categories added later do not fit the old fixed list
            migrationBuilder.Sql(@"
UPDATE [Assets] SET [Category] = N'Other'
WHERE [Category] NOT IN (N'Laptop', N'Monitor', N'Phone', N'SIM', N'IDCard', N'Other');");

            migrationBuilder.DropTable(
                name: "AssetCategories");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Assets_Category",
                table: "Assets",
                sql: "[Category] IN ('Laptop','Monitor','Phone','SIM','IDCard','Other')");
        }
    }
}
