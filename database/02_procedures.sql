-- Error numbers: 50404 = not found, 50409 = breaks a rule. The website shows the message for a broken rule.

CREATE OR ALTER PROCEDURE dbo.usp_GetClients
AS
BEGIN
    SET NOCOUNT ON;

    -- CROSS JOIN pairs every client with every setting, so missing answers can be counted.
    WITH Setup AS
    (
        SELECT c.ClientId, COUNT(*) AS RequiredCount, COUNT(cs.SettingId) AS DoneCount
        FROM dbo.Client c
        CROSS JOIN dbo.Setting s
        LEFT JOIN dbo.ClientSetting cs ON cs.ClientId = c.ClientId AND cs.SettingId = s.SettingId
        WHERE s.IsRequired = 1
        GROUP BY c.ClientId
    ),
    Tickets AS
    (
        SELECT ClientId, COUNT(*) AS OpenTickets FROM dbo.Ticket WHERE ResolvedAtUtc IS NULL GROUP BY ClientId
    )
    SELECT c.ClientId, c.Name, c.AccountManager, c.TargetGoLiveOn, c.WentLiveOn, c.SignedOffBy,
           ISNULL(s.RequiredCount, 0) AS RequiredCount, ISNULL(s.DoneCount, 0) AS DoneCount,
           ISNULL(t.OpenTickets, 0) AS OpenTickets
    FROM dbo.Client c
    LEFT JOIN Setup s ON s.ClientId = c.ClientId
    LEFT JOIN Tickets t ON t.ClientId = c.ClientId
    ORDER BY CASE WHEN c.WentLiveOn IS NULL THEN 0 ELSE 1 END, c.TargetGoLiveOn, c.Name;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetClientSettings @ClientId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT s.SettingId, s.Name, s.HelpText, s.IsRequired, cs.Value
    FROM dbo.Setting s
    LEFT JOIN dbo.ClientSetting cs ON cs.SettingId = s.SettingId AND cs.ClientId = @ClientId
    ORDER BY s.SettingId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetSettingChanges @ClientId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (10) s.Name AS SettingName, ch.OldValue, ch.NewValue, ch.ChangedBy, ch.ChangedAtUtc
    FROM dbo.SettingChange ch
    JOIN dbo.Setting s ON s.SettingId = ch.SettingId
    WHERE ch.ClientId = @ClientId
    ORDER BY ch.SettingChangeId DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetClient @ClientId INT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT ClientId, Name, AccountManager, TargetGoLiveOn, WentLiveOn, SignedOffBy
    FROM dbo.Client WHERE ClientId = @ClientId;
    EXEC dbo.usp_GetClientSettings @ClientId;
    EXEC dbo.usp_GetSettingChanges @ClientId;
    SELECT TicketId, Title, Priority, RaisedAtUtc, DueAtUtc, WaitingSinceUtc, ResolvedAtUtc
    FROM dbo.Ticket WHERE ClientId = @ClientId
    ORDER BY RaisedAtUtc DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_AddClient
    @Name NVARCHAR(100), @AccountManager NVARCHAR(100), @TargetGoLiveOn DATE
AS
BEGIN
    SET NOCOUNT ON;
    -- The unique constraint would also stop this, but with a message nobody could read.
    IF EXISTS (SELECT 1 FROM dbo.Client WHERE Name = @Name) THROW 50409, 'There is already a client with that name.', 1;
    INSERT dbo.Client (Name, AccountManager, TargetGoLiveOn) VALUES (@Name, @AccountManager, @TargetGoLiveOn);
    SELECT CAST(SCOPE_IDENTITY() AS INT) AS ClientId;
END
GO

-- @Settings is JSON: [{"settingId":1,"value":"..."}]. An empty value removes the answer.
CREATE OR ALTER PROCEDURE dbo.usp_SaveClientSettings
    @ClientId INT, @Settings NVARCHAR(MAX), @NowUtc DATETIME2(0), @UserName NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON; -- Any error undoes the whole transaction.
    BEGIN TRANSACTION;

    DECLARE @WentLiveOn DATE, @Found BIT = 0;
    -- UPDLOCK makes saving and going live wait for each other.
    SELECT @Found = 1, @WentLiveOn = WentLiveOn FROM dbo.Client WITH (UPDLOCK) WHERE ClientId = @ClientId;
    IF @Found = 0 THROW 50404, 'That client does not exist.', 1;

    -- Keep only the answers that are different from what is saved.
    DECLARE @Changed TABLE (SettingId INT PRIMARY KEY, OldValue NVARCHAR(200), NewValue NVARCHAR(200));
    INSERT @Changed (SettingId, OldValue, NewValue)
    SELECT s.SettingId, cs.Value, NULLIF(LTRIM(RTRIM(j.Value)), '')
    FROM OPENJSON(@Settings) WITH (SettingId INT '$.settingId', Value NVARCHAR(200) '$.value') j
    JOIN dbo.Setting s ON s.SettingId = j.SettingId
    LEFT JOIN dbo.ClientSetting cs ON cs.SettingId = s.SettingId AND cs.ClientId = @ClientId
    WHERE ISNULL(cs.Value, '') <> ISNULL(LTRIM(RTRIM(j.Value)), '') COLLATE Latin1_General_BIN2;

    IF @WentLiveOn IS NOT NULL AND EXISTS
        (SELECT 1 FROM @Changed c JOIN dbo.Setting s ON s.SettingId = c.SettingId WHERE s.IsRequired = 1 AND c.NewValue IS NULL)
        THROW 50409, 'A live client must keep every required setting.', 1;

    DELETE cs FROM dbo.ClientSetting cs JOIN @Changed c ON c.SettingId = cs.SettingId
    WHERE cs.ClientId = @ClientId AND c.NewValue IS NULL;

    UPDATE cs SET Value = c.NewValue FROM dbo.ClientSetting cs JOIN @Changed c ON c.SettingId = cs.SettingId
    WHERE cs.ClientId = @ClientId AND c.NewValue IS NOT NULL;

    INSERT dbo.ClientSetting (ClientId, SettingId, Value)
    SELECT @ClientId, SettingId, NewValue FROM @Changed WHERE OldValue IS NULL AND NewValue IS NOT NULL;

    INSERT dbo.SettingChange (ClientId, SettingId, OldValue, NewValue, ChangedBy, ChangedAtUtc)
    SELECT @ClientId, SettingId, OldValue, NewValue, @UserName, @NowUtc FROM @Changed;

    COMMIT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GoLive @ClientId INT, @SignedOffBy NVARCHAR(100), @Today DATE
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    DECLARE @WentLiveOn DATE, @Found BIT = 0, @Missing NVARCHAR(1000), @Message NVARCHAR(2000);
    SELECT @Found = 1, @WentLiveOn = WentLiveOn FROM dbo.Client WITH (UPDLOCK) WHERE ClientId = @ClientId;
    IF @Found = 0 THROW 50404, 'That client does not exist.', 1;
    IF @WentLiveOn IS NOT NULL THROW 50409, 'That client is already live.', 1;

    SELECT @Missing = STRING_AGG(s.Name, ', ') WITHIN GROUP (ORDER BY s.SettingId)
    FROM dbo.Setting s
    WHERE s.IsRequired = 1
      AND NOT EXISTS (SELECT 1 FROM dbo.ClientSetting cs WHERE cs.ClientId = @ClientId AND cs.SettingId = s.SettingId);

    IF @Missing IS NOT NULL
    BEGIN
        SET @Message = CONCAT('Still needed before going live: ', @Missing, '.');
        THROW 50409, @Message, 1;
    END

    UPDATE dbo.Client SET WentLiveOn = @Today, SignedOffBy = @SignedOffBy WHERE ClientId = @ClientId;
    COMMIT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetBoard
AS
BEGIN
    SET NOCOUNT ON;
    SELECT t.TicketId, t.Title, t.Priority, c.Name AS ClientName, t.RaisedAtUtc, t.DueAtUtc, t.WaitingSinceUtc
    FROM dbo.Ticket t
    JOIN dbo.Client c ON c.ClientId = t.ClientId
    WHERE t.ResolvedAtUtc IS NULL
    ORDER BY t.DueAtUtc, t.TicketId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetTicket @TicketId INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ClientId INT = (SELECT ClientId FROM dbo.Ticket WHERE TicketId = @TicketId);

    SELECT t.TicketId, t.ClientId, c.Name AS ClientName, c.AccountManager, t.Title, t.Description, t.Priority,
           t.RaisedBy, t.RaisedAtUtc, t.DueAtUtc, t.WaitingSinceUtc, t.ResolvedAtUtc, t.Version
    FROM dbo.Ticket t
    JOIN dbo.Client c ON c.ClientId = t.ClientId
    WHERE t.TicketId = @TicketId;

    EXEC dbo.usp_GetClientSettings @ClientId;
    EXEC dbo.usp_GetSettingChanges @ClientId;
    SELECT Body, Author, CreatedAtUtc FROM dbo.TicketNote WHERE TicketId = @TicketId ORDER BY TicketNoteId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_AddTicket
    @ClientId INT, @Title NVARCHAR(150), @Description NVARCHAR(2000), @Priority TINYINT,
    @RaisedAtUtc DATETIME2(0), @DueAtUtc DATETIME2(0), @UserName NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.Client WHERE ClientId = @ClientId AND WentLiveOn IS NOT NULL)
        THROW 50409, 'Tickets can only be raised for live clients.', 1;

    INSERT dbo.Ticket (ClientId, Title, Description, Priority, RaisedBy, RaisedAtUtc, DueAtUtc)
    VALUES (@ClientId, @Title, @Description, @Priority, @UserName, @RaisedAtUtc, @DueAtUtc);
    SELECT CAST(SCOPE_IDENTITY() AS INT) AS TicketId;
END
GO

-- @Version is what the user was looking at. If someone else has saved since, nothing is changed.
CREATE OR ALTER PROCEDURE dbo.usp_UpdateTicket
    @TicketId INT, @Version BINARY(8), @DueAtUtc DATETIME2(0), @WaitingSinceUtc DATETIME2(0),
    @ResolvedAtUtc DATETIME2(0), @Note NVARCHAR(2000), @NowUtc DATETIME2(0), @UserName NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    UPDATE dbo.Ticket
    SET DueAtUtc = @DueAtUtc, WaitingSinceUtc = @WaitingSinceUtc, ResolvedAtUtc = @ResolvedAtUtc
    WHERE TicketId = @TicketId AND Version = @Version;

    IF @@ROWCOUNT = 0
        THROW 50409, 'Someone else changed this ticket while you had it open. Check their change, then try again.', 1;

    INSERT dbo.TicketNote (TicketId, Body, Author, CreatedAtUtc) VALUES (@TicketId, @Note, @UserName, @NowUtc);
    COMMIT;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_AddNote
    @TicketId INT, @Note NVARCHAR(2000), @NowUtc DATETIME2(0), @UserName NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.Ticket WHERE TicketId = @TicketId) THROW 50404, 'That ticket does not exist.', 1;
    INSERT dbo.TicketNote (TicketId, Body, Author, CreatedAtUtc) VALUES (@TicketId, @Note, @UserName, @NowUtc);
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetBankHolidays
AS
BEGIN
    SET NOCOUNT ON;
    SELECT HolidayOn FROM dbo.BankHoliday;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_GetPasswordHash @UserName NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT PasswordHash FROM dbo.AppUser WHERE UserName = @UserName;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_CheckHealth
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) AS Settings FROM dbo.Setting;
END
GO

-- The website's account only needs this role. It can run the procedures but cannot touch the tables directly.
IF DATABASE_PRINCIPAL_ID('handover_web') IS NULL CREATE ROLE handover_web;
GO
GRANT EXECUTE ON SCHEMA::dbo TO handover_web;
GO
