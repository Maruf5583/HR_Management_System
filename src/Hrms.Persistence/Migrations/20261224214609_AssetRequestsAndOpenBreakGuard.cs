using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hrms.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssetRequestsAndOpenBreakGuard : Migration
    {
        // Some databases already have AssetRequests (created outside migrations), so every
        // statement checks first. A plain CreateTable would stop the application from starting.

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[dbo].[AssetRequests]', N'U') IS NULL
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
        CONSTRAINT [FK_AssetRequests_Assets] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([AssetId])
    );

-- A table made elsewhere may cascade deletes; the model keeps request history instead.
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AssetRequests_Assets' AND delete_referential_action <> 0)
BEGIN
    ALTER TABLE [dbo].[AssetRequests] DROP CONSTRAINT [FK_AssetRequests_Assets];
    ALTER TABLE [dbo].[AssetRequests] ADD CONSTRAINT [FK_AssetRequests_Assets]
        FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([AssetId]);
END

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AssetRequests_Employees')
    ALTER TABLE [dbo].[AssetRequests] ADD CONSTRAINT [FK_AssetRequests_Employees]
        FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AssetRequests_AssetId' AND object_id = OBJECT_ID(N'[dbo].[AssetRequests]'))
    CREATE INDEX [IX_AssetRequests_AssetId] ON [dbo].[AssetRequests] ([AssetId]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AssetRequests_EmployeeId' AND object_id = OBJECT_ID(N'[dbo].[AssetRequests]'))
    CREATE INDEX [IX_AssetRequests_EmployeeId] ON [dbo].[AssetRequests] ([EmployeeId]);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AssetRequests_Status' AND object_id = OBJECT_ID(N'[dbo].[AssetRequests]'))
    CREATE INDEX [IX_AssetRequests_Status] ON [dbo].[AssetRequests] ([Status]);
");

            // Days that already have two open breaks would block the unique index:
            // keep the newest one open and close the rest with zero minutes.
            migrationBuilder.Sql(@"
                WITH Ranked AS (
                    SELECT BreakStartUtc, BreakEndUtc,
                           ROW_NUMBER() OVER (PARTITION BY AttendanceDayId ORDER BY BreakStartUtc DESC) AS RowNo
                    FROM AttendanceBreaks
                    WHERE BreakEndUtc IS NULL)
                UPDATE Ranked SET BreakEndUtc = BreakStartUtc WHERE RowNo > 1;");

            migrationBuilder.CreateIndex(
                name: "UQ_AttendanceBreaks_Open",
                table: "AttendanceBreaks",
                column: "AttendanceDayId",
                unique: true,
                filter: "[BreakEndUtc] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // AssetRequests may predate this migration, so rolling back must not destroy its data.
            migrationBuilder.DropIndex(
                name: "UQ_AttendanceBreaks_Open",
                table: "AttendanceBreaks");
        }
    }
}
