IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE TABLE [Events] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizerId] uniqueidentifier NOT NULL,
        [Slug] varchar(120) NOT NULL,
        [Title] nvarchar(160) NOT NULL,
        [Venue] nvarchar(160) NOT NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [Status] tinyint NOT NULL,
        [IsDeleted] bit NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Events] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE TABLE [Seats] (
        [Id] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [Label] nvarchar(20) NOT NULL,
        [Tier] nvarchar(60) NOT NULL,
        [PriceAmount] decimal(12,3) NOT NULL,
        [PriceCurrency] varchar(3) NOT NULL,
        [ActiveHoldId] uniqueidentifier NULL,
        [HoldExpiresAt] datetimeoffset NULL,
        [SoldOrderId] uniqueidentifier NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Seats] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_Seats_Id_EventId] UNIQUE ([Id], [EventId]),
        CONSTRAINT [FK_Seats_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE TABLE [Holds] (
        [Id] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [SeatId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [Status] tinyint NOT NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Holds] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Holds_Seats_SeatId_EventId] FOREIGN KEY ([SeatId], [EventId]) REFERENCES [Seats] ([Id], [EventId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE TABLE [Orders] (
        [Id] uniqueidentifier NOT NULL,
        [HoldId] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [SeatId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [TotalAmount] decimal(12,3) NOT NULL,
        [TotalCurrency] varchar(3) NOT NULL,
        [Status] tinyint NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [PaidAt] datetimeoffset NULL,
        [PaymentReference] varchar(120) NULL,
        [RefundReference] varchar(120) NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Orders_Holds_HoldId] FOREIGN KEY ([HoldId]) REFERENCES [Holds] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_Seats_SeatId_EventId] FOREIGN KEY ([SeatId], [EventId]) REFERENCES [Seats] ([Id], [EventId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Events_Slug] ON [Events] ([Slug]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE INDEX [IX_Events_StartsAt_Id] ON [Events] ([StartsAt], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE INDEX [IX_Holds_SeatId_EventId] ON [Holds] ([SeatId], [EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE INDEX [IX_Holds_Status_ExpiresAt] ON [Holds] ([Status], [ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE INDEX [IX_Orders_CustomerId_CreatedAt_Id] ON [Orders] ([CustomerId], [CreatedAt], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Orders_HoldId] ON [Orders] ([HoldId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Orders_SeatId] ON [Orders] ([SeatId]) WHERE [Status] = 1');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE INDEX [IX_Orders_SeatId_EventId] ON [Orders] ([SeatId], [EventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Seats_EventId_Label] ON [Seats] ([EventId], [Label]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030200351_InitialInventory'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261030200351_InitialInventory', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030201548_BookingIdempotency'
)
BEGIN
    CREATE TABLE [IdempotencyRecords] (
        [CustomerId] uniqueidentifier NOT NULL,
        [Key] uniqueidentifier NOT NULL,
        [Operation] varchar(20) NOT NULL,
        [Request] varchar(100) NOT NULL,
        [OrderId] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_IdempotencyRecords] PRIMARY KEY ([CustomerId], [Key], [Operation])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030201548_BookingIdempotency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261030201548_BookingIdempotency', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE TABLE [Inbox] (
        [MessageId] uniqueidentifier NOT NULL,
        [Consumer] varchar(40) NOT NULL,
        [ProcessedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Inbox] PRIMARY KEY ([Consumer], [MessageId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE TABLE [Notifications] (
        [OrderId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Message] nvarchar(240) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([OrderId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE TABLE [Outbox] (
        [Id] uniqueidentifier NOT NULL,
        [Kind] varchar(80) NOT NULL,
        [Payload] nvarchar(max) NOT NULL,
        [TraceParent] varchar(128) NULL,
        [OccurredAt] datetimeoffset NOT NULL,
        [PublishedAt] datetimeoffset NULL,
        [NextAttemptAt] datetimeoffset NOT NULL,
        [Attempts] int NOT NULL,
        CONSTRAINT [PK_Outbox] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE TABLE [RevenueFacts] (
        [OrderId] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [Amount] decimal(12,3) NOT NULL,
        [Currency] varchar(3) NOT NULL,
        [PaidAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_RevenueFacts] PRIMARY KEY ([OrderId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE TABLE [Tickets] (
        [OrderId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Pdf] varbinary(max) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Tickets] PRIMARY KEY ([OrderId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE INDEX [IX_Notifications_CustomerId_CreatedAt] ON [Notifications] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Outbox_NextAttemptAt_OccurredAt] ON [Outbox] ([NextAttemptAt], [OccurredAt]) WHERE [PublishedAt] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE INDEX [IX_RevenueFacts_EventId_Currency_PaidAt] ON [RevenueFacts] ([EventId], [Currency], [PaidAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    CREATE INDEX [IX_Tickets_CustomerId_CreatedAt] ON [Tickets] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030203756_DurableMessaging'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261030203756_DurableMessaging', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [Email] nvarchar(254) NOT NULL,
        [DisplayName] nvarchar(80) NOT NULL,
        [PasswordHash] varchar(512) NOT NULL,
        [Role] varchar(20) NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE TABLE [RefreshFamilies] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [RevokedAt] datetimeoffset NULL,
        CONSTRAINT [PK_RefreshFamilies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshFamilies_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE TABLE [RefreshCredentials] (
        [Hash] varchar(64) NOT NULL,
        [FamilyId] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ConsumedAt] datetimeoffset NULL,
        [ReplacedByHash] varchar(64) NULL,
        CONSTRAINT [PK_RefreshCredentials] PRIMARY KEY ([Hash]),
        CONSTRAINT [FK_RefreshCredentials_RefreshFamilies_FamilyId] FOREIGN KEY ([FamilyId]) REFERENCES [RefreshFamilies] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE INDEX [IX_RefreshCredentials_FamilyId] ON [RefreshCredentials] ([FamilyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE INDEX [IX_RefreshFamilies_ExpiresAt] ON [RefreshFamilies] ([ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE INDEX [IX_RefreshFamilies_UserId] ON [RefreshFamilies] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030205333_RotatingSessions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261030205333_RotatingSessions', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030211549_RevenueExports'
)
BEGIN
    CREATE TABLE [ReportJobs] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizerId] uniqueidentifier NOT NULL,
        [FromUtc] datetimeoffset NOT NULL,
        [UntilUtc] datetimeoffset NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [Status] varchar(20) NOT NULL,
        [Csv] nvarchar(max) NULL,
        [Failure] nvarchar(160) NULL,
        CONSTRAINT [PK_ReportJobs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030211549_RevenueExports'
)
BEGIN
    CREATE INDEX [IX_ReportJobs_OrganizerId_CreatedAt] ON [ReportJobs] ([OrganizerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030211549_RevenueExports'
)
BEGIN
    CREATE INDEX [IX_ReportJobs_Status_CreatedAt] ON [ReportJobs] ([Status], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261030211549_RevenueExports'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261030211549_RevenueExports', N'10.0.14');
END;

COMMIT;
GO

