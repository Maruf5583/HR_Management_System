using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hrms.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetRequests : Migration
    {
        // Some databases already have this table (created outside migrations), so every
        // statement checks first. Fresh databases get the table the model expects.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[dbo].[AssetRequests]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AssetRequests] (
        [RequestId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [AssetId] uniqueidentifier NOT NULL,
        [EmployeeId] uniqueidentifier NOT NULL,
        [IssueType] nvarchar(50) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [AdminNotes] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2(7) NOT NULL,
        [ResolvedAtUtc] datetime2(7) NULL,
        [ResolvedByUserId] uniqueidentifier NULL,
        CONSTRAINT [PK_AssetRequests] PRIMARY KEY ([RequestId]),
        CONSTRAINT [FK_AssetRequests_Assets] FOREIGN KEY ([AssetId])
            REFERENCES [Assets] ([AssetId]) ON DELETE CASCADE
    );
    CREATE INDEX [IX_AssetRequests_AssetId] ON [dbo].[AssetRequests] ([AssetId]);
    CREATE INDEX [IX_AssetRequests_EmployeeId] ON [dbo].[AssetRequests] ([EmployeeId]);
    CREATE INDEX [IX_AssetRequests_Status] ON [dbo].[AssetRequests] ([Status]);
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The table may predate this migration, so rolling back must not destroy its data.
        }
    }
}
