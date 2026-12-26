-- Safe to run more than once: each table is only created if it is missing.

IF OBJECT_ID('dbo.Client') IS NULL
CREATE TABLE dbo.Client
(
    ClientId       INT IDENTITY PRIMARY KEY,
    Name           NVARCHAR(100) NOT NULL CONSTRAINT UQ_Client_Name UNIQUE,
    AccountManager NVARCHAR(100) NOT NULL,
    TargetGoLiveOn DATE          NOT NULL,
    WentLiveOn     DATE          NULL, -- NULL means still being set up.
    SignedOffBy    NVARCHAR(100) NULL,
    CONSTRAINT CK_Client_SignOff CHECK
        ((WentLiveOn IS NULL AND SignedOffBy IS NULL) OR (WentLiveOn IS NOT NULL AND SignedOffBy IS NOT NULL))
);
GO

-- The questions asked about every client. A new one is a new row, not a new column.
IF OBJECT_ID('dbo.Setting') IS NULL
CREATE TABLE dbo.Setting
(
    SettingId  INT           NOT NULL PRIMARY KEY,
    Name       NVARCHAR(80)  NOT NULL CONSTRAINT UQ_Setting_Name UNIQUE,
    HelpText   NVARCHAR(200) NOT NULL,
    IsRequired BIT           NOT NULL
);
GO

IF OBJECT_ID('dbo.ClientSetting') IS NULL
CREATE TABLE dbo.ClientSetting
(
    ClientId  INT           NOT NULL CONSTRAINT FK_ClientSetting_Client REFERENCES dbo.Client,
    SettingId INT           NOT NULL CONSTRAINT FK_ClientSetting_Setting REFERENCES dbo.Setting,
    Value     NVARCHAR(200) NOT NULL,
    CONSTRAINT PK_ClientSetting PRIMARY KEY (ClientId, SettingId)
);
GO

IF OBJECT_ID('dbo.SettingChange') IS NULL
CREATE TABLE dbo.SettingChange
(
    SettingChangeId INT IDENTITY PRIMARY KEY,
    ClientId        INT           NOT NULL CONSTRAINT FK_SettingChange_Client REFERENCES dbo.Client,
    SettingId       INT           NOT NULL CONSTRAINT FK_SettingChange_Setting REFERENCES dbo.Setting,
    OldValue        NVARCHAR(200) NULL,
    NewValue        NVARCHAR(200) NULL,
    ChangedBy       NVARCHAR(100) NOT NULL,
    ChangedAtUtc    DATETIME2(0)  NOT NULL,
    INDEX IX_SettingChange_Client (ClientId, SettingChangeId)
);
GO

IF OBJECT_ID('dbo.Ticket') IS NULL
CREATE TABLE dbo.Ticket
(
    TicketId        INT IDENTITY(1001, 1) PRIMARY KEY,
    ClientId        INT            NOT NULL CONSTRAINT FK_Ticket_Client REFERENCES dbo.Client,
    Title           NVARCHAR(150)  NOT NULL,
    Description     NVARCHAR(2000) NOT NULL,
    Priority        TINYINT        NOT NULL CONSTRAINT CK_Ticket_Priority CHECK (Priority IN (1, 2, 3)),
    RaisedBy        NVARCHAR(100)  NOT NULL,
    RaisedAtUtc     DATETIME2(0)   NOT NULL,
    DueAtUtc        DATETIME2(0)   NOT NULL,
    WaitingSinceUtc DATETIME2(0)   NULL, -- Set while the client owes us an answer.
    ResolvedAtUtc   DATETIME2(0)   NULL,
    Version         ROWVERSION     NOT NULL, -- Changes by itself on every update.
    CONSTRAINT CK_Ticket_NotBoth CHECK (WaitingSinceUtc IS NULL OR ResolvedAtUtc IS NULL)
);
GO

-- The board only ever reads unresolved tickets, so the index only holds those.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Ticket_Unresolved')
CREATE INDEX IX_Ticket_Unresolved ON dbo.Ticket (DueAtUtc) INCLUDE (ClientId, Title, Priority, WaitingSinceUtc)
WHERE ResolvedAtUtc IS NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Ticket_Client')
CREATE INDEX IX_Ticket_Client ON dbo.Ticket (ClientId, RaisedAtUtc);
GO

IF OBJECT_ID('dbo.TicketNote') IS NULL
CREATE TABLE dbo.TicketNote
(
    TicketNoteId INT IDENTITY PRIMARY KEY,
    TicketId     INT            NOT NULL CONSTRAINT FK_TicketNote_Ticket REFERENCES dbo.Ticket,
    Body         NVARCHAR(2000) NOT NULL,
    Author       NVARCHAR(100)  NOT NULL,
    CreatedAtUtc DATETIME2(0)   NOT NULL,
    INDEX IX_TicketNote_Ticket (TicketId, TicketNoteId)
);
GO

IF OBJECT_ID('dbo.BankHoliday') IS NULL
CREATE TABLE dbo.BankHoliday (HolidayOn DATE NOT NULL PRIMARY KEY);
GO

IF OBJECT_ID('dbo.AppUser') IS NULL
CREATE TABLE dbo.AppUser
(
    UserName     NVARCHAR(100) NOT NULL PRIMARY KEY,
    PasswordHash VARCHAR(200)  NOT NULL
);
GO
