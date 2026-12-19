using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Infrastructure.Persistence;

public static class WorkspaceSchema
{
    // EnsureCreated skips model additions when the original six tables already exist.
    public static async Task InitializeAsync(this CorridorSyncDbContext db)
    {
        if (await db.Database.EnsureCreatedAsync()) return;
        await db.Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH('dbo.Shipments','Revision') IS NULL
                ALTER TABLE dbo.Shipments ADD Revision int NOT NULL DEFAULT 0,
                    VehicleRegistration nvarchar(24) NULL, DriverName nvarchar(80) NULL;
            IF COL_LENGTH('dbo.ManifestLineItems','LineNumber') IS NULL
                ALTER TABLE dbo.ManifestLineItems ADD LineNumber int NOT NULL DEFAULT 1,
                    PermitFileName nvarchar(120) NULL, ReviewedDutyRatePct decimal(19,4) NULL;
            IF OBJECT_ID('dbo.PermitDocuments','U') IS NULL
                CREATE TABLE dbo.PermitDocuments (
                    LineId uniqueidentifier NOT NULL PRIMARY KEY REFERENCES dbo.ManifestLineItems(Id) ON DELETE CASCADE,
                    Content varbinary(max) NOT NULL);
            IF OBJECT_ID('dbo.WorkspaceUsers','U') IS NULL
            BEGIN
                CREATE TABLE dbo.WorkspaceUsers (
                    Id uniqueidentifier NOT NULL PRIMARY KEY, WorkspaceId uniqueidentifier NOT NULL,
                    Workspace nvarchar(100) NOT NULL, Name nvarchar(80) NOT NULL,
                    Email nvarchar(254) NOT NULL, Role nvarchar(32) NOT NULL, IsOwner bit NOT NULL,
                    PasswordHash nvarchar(max) NOT NULL, SessionStamp uniqueidentifier NOT NULL, Disabled bit NOT NULL);
                CREATE UNIQUE INDEX IX_WorkspaceUsers_Email ON dbo.WorkspaceUsers(Email);
            END
            IF OBJECT_ID('dbo.TeamInvites','U') IS NULL
                CREATE TABLE dbo.TeamInvites (
                    CodeHash nvarchar(64) NOT NULL PRIMARY KEY, OwnerId uniqueidentifier NOT NULL,
                    Email nvarchar(254) NOT NULL, Role nvarchar(32) NOT NULL, ExpiresAt datetime2 NOT NULL);
            IF OBJECT_ID('dbo.ShipmentEvents','U') IS NULL
            BEGIN
                CREATE TABLE dbo.ShipmentEvents (
                    Id uniqueidentifier NOT NULL PRIMARY KEY, ShipmentId uniqueidentifier NOT NULL,
                    UserId uniqueidentifier NULL, CreatedAt datetime2 NOT NULL, Message nvarchar(500) NOT NULL);
                CREATE INDEX IX_ShipmentEvents_ShipmentId ON dbo.ShipmentEvents(ShipmentId);
            END
            """);
    }
}
