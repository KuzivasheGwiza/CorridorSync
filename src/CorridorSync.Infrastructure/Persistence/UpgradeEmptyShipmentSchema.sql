-- One-time upgrade for the original EnsureCreated schema, which omitted get-only properties.
-- Never invent missing references for existing shipment records.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.Shipments', 'AgentId') IS NULL
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Shipments WITH (TABLOCKX, HOLDLOCK))
        THROW 51000, 'Existing shipments require a reference data backfill.', 1;
    ALTER TABLE dbo.Shipments ADD
        AgentId uniqueidentifier NOT NULL,
        AssetId uniqueidentifier NOT NULL,
        DriverId uniqueidentifier NOT NULL,
        CorridorCode nvarchar(max) NOT NULL,
        EstimatedBorderArrival datetime2 NOT NULL,
        CreatedAt datetime2 NOT NULL;
END;
COMMIT;
