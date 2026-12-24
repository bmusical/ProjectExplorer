/*
	Project Nest sharing database - upgrade 002.

	Adds caller-address tracking to an existing ProjectNestSharing database
	created before CallerAddress existed. Safe to run more than once.

	Fixes: "Procedure or function usp_Share_Create has too many arguments specified."
    Runs against the current database. ProjectNest.Server applies it automatically
    at startup when usp_Share_Create lacks @CallerAddress.
*/

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'dbo.ShareEvents', N'CallerAddress') IS NULL
	ALTER TABLE dbo.ShareEvents ADD CallerAddress NVARCHAR(64) NULL;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Share_Create
	@EggId            UNIQUEIDENTIFIER,
	@ShareId          UNIQUEIDENTIFIER,
	@EventId          UNIQUEIDENTIFIER,
	@SchemaVersion    INT,
	@CreatedUtc       DATETIME2(3),
	@ExpiresUtc       DATETIME2(3),
	@SenderLabel      NVARCHAR(80),
	@ProjectName      NVARCHAR(200),
	@SourceProjectId  UNIQUEIDENTIFIER,
	@PayloadJson      NVARCHAR(MAX),
	@PayloadSha256    CHAR(64),
	@ByteLength       INT,
	@Code             NVARCHAR(8),
	@CallerAddress    NVARCHAR(64) = NULL
AS
BEGIN
	SET NOCOUNT ON;
	SET XACT_ABORT ON;

	BEGIN TRY
		BEGIN TRANSACTION;

		INSERT INTO dbo.NestEggs
			(Id, SchemaVersion, CreatedUtc, ExpiresUtc, SenderLabel, ProjectName, SourceProjectId, PayloadJson, PayloadSha256, ByteLength)
		VALUES
			(@EggId, @SchemaVersion, @CreatedUtc, @ExpiresUtc, @SenderLabel, @ProjectName, @SourceProjectId, @PayloadJson, @PayloadSha256, @ByteLength);

		INSERT INTO dbo.Shares
			(Id, EggId, Code, CreatedUtc, ExpiresUtc, FetchCount, ImportCount)
		VALUES
			(@ShareId, @EggId, @Code, @CreatedUtc, @ExpiresUtc, 0, 0);

		INSERT INTO dbo.ShareEvents
			(Id, ShareId, EggId, EventType, OccurredUtc, MachineLabel, Detail, CallerAddress)
		VALUES
			(@EventId, @ShareId, @EggId, N'Created', @CreatedUtc, @SenderLabel, @ProjectName, @CallerAddress);

		COMMIT TRANSACTION;
		RETURN 0;
	END TRY
	BEGIN CATCH
		IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
		THROW;
	END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShareEvent_Insert
	@EventId       UNIQUEIDENTIFIER,
	@ShareId       UNIQUEIDENTIFIER,
	@EggId         UNIQUEIDENTIFIER,
	@EventType     NVARCHAR(20),
	@OccurredUtc   DATETIME2(3),
	@MachineLabel  NVARCHAR(80) = NULL,
	@Detail        NVARCHAR(500) = NULL,
	@CallerAddress NVARCHAR(64) = NULL
AS
BEGIN
	SET NOCOUNT ON;
	INSERT INTO dbo.ShareEvents
		(Id, ShareId, EggId, EventType, OccurredUtc, MachineLabel, Detail, CallerAddress)
	VALUES
		(@EventId, @ShareId, @EggId, @EventType, @OccurredUtc, @MachineLabel, @Detail, @CallerAddress);
	RETURN 0;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Share_RecordFetch
	@ShareId       UNIQUEIDENTIFIER,
	@EggId         UNIQUEIDENTIFIER,
	@EventId       UNIQUEIDENTIFIER,
	@OccurredUtc   DATETIME2(3),
	@MachineLabel  NVARCHAR(80) = NULL,
	@CallerAddress NVARCHAR(64) = NULL
AS
BEGIN
	SET NOCOUNT ON;
	SET XACT_ABORT ON;

	BEGIN TRY
		BEGIN TRANSACTION;

		UPDATE dbo.Shares SET FetchCount = FetchCount + 1 WHERE Id = @ShareId;

		INSERT INTO dbo.ShareEvents
			(Id, ShareId, EggId, EventType, OccurredUtc, MachineLabel, Detail, CallerAddress)
		VALUES
			(@EventId, @ShareId, @EggId, N'Fetched', @OccurredUtc, @MachineLabel, NULL, @CallerAddress);

		COMMIT TRANSACTION;
		RETURN 0;
	END TRY
	BEGIN CATCH
		IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
		THROW;
	END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Share_RecordImport
	@ShareId       UNIQUEIDENTIFIER,
	@EggId         UNIQUEIDENTIFIER,
	@EventId       UNIQUEIDENTIFIER,
	@OccurredUtc   DATETIME2(3),
	@MachineLabel  NVARCHAR(80) = NULL,
	@Detail        NVARCHAR(500) = NULL,
	@CallerAddress NVARCHAR(64) = NULL
AS
BEGIN
	SET NOCOUNT ON;
	SET XACT_ABORT ON;

	BEGIN TRY
		BEGIN TRANSACTION;

		UPDATE dbo.Shares SET ImportCount = ImportCount + 1 WHERE Id = @ShareId;

		INSERT INTO dbo.ShareEvents
			(Id, ShareId, EggId, EventType, OccurredUtc, MachineLabel, Detail, CallerAddress)
		VALUES
			(@EventId, @ShareId, @EggId, N'Imported', @OccurredUtc, @MachineLabel, @Detail, @CallerAddress);

		COMMIT TRANSACTION;
		RETURN 0;
	END TRY
	BEGIN CATCH
		IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
		THROW;
	END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Share_Revoke
	@ShareId       UNIQUEIDENTIFIER,
	@EggId         UNIQUEIDENTIFIER,
	@EventId       UNIQUEIDENTIFIER,
	@OccurredUtc   DATETIME2(3),
	@MachineLabel  NVARCHAR(80) = NULL,
	@CallerAddress NVARCHAR(64) = NULL
AS
BEGIN
	SET NOCOUNT ON;
	SET XACT_ABORT ON;

	BEGIN TRY
		BEGIN TRANSACTION;

		UPDATE dbo.Shares
		SET RevokedUtc = @OccurredUtc
		WHERE Id = @ShareId AND RevokedUtc IS NULL;

		IF @@ROWCOUNT = 0
		BEGIN
			ROLLBACK TRANSACTION;
			RETURN 1;
		END

		INSERT INTO dbo.ShareEvents
			(Id, ShareId, EggId, EventType, OccurredUtc, MachineLabel, Detail, CallerAddress)
		VALUES
			(@EventId, @ShareId, @EggId, N'Revoked', @OccurredUtc, @MachineLabel, NULL, @CallerAddress);

		COMMIT TRANSACTION;
		RETURN 0;
	END TRY
	BEGIN CATCH
		IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
		THROW;
	END CATCH
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_ShareEvent_List
	@ShareId UNIQUEIDENTIFIER
AS
BEGIN
	SET NOCOUNT ON;

	SELECT EventType, OccurredUtc, MachineLabel, Detail, CallerAddress
	FROM dbo.ShareEvents
	WHERE ShareId = @ShareId
	ORDER BY OccurredUtc, Id;
END
GO
