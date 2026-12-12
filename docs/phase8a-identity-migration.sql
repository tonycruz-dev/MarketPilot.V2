IF OBJECT_ID(N'[dbo].[__MarketPilotIdentityMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [dbo].[__MarketPilotIdentityMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___MarketPilotIdentityMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [IsEnabled] bit NOT NULL,
        [CanAccessPrivatePortfolio] bit NOT NULL,
        [CanUseCopilot] bit NOT NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [DisabledAtUtc] datetimeoffset NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[SecurityAuditRecords] (
        [Id] bigint NOT NULL IDENTITY,
        [ActorUserId] nvarchar(450) NOT NULL,
        [SubjectUserId] nvarchar(450) NOT NULL,
        [Action] nvarchar(80) NOT NULL,
        [OccurredAtUtc] datetimeoffset NOT NULL,
        CONSTRAINT [PK_SecurityAuditRecords] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [dbo].[AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [dbo].[AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE TABLE [dbo].[AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [dbo].[AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [dbo].[AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [dbo].[AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [dbo].[AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [dbo].[AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [dbo].[AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [dbo].[AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    CREATE INDEX [IX_SecurityAuditRecords_OccurredAtUtc] ON [dbo].[SecurityAuditRecords] ([OccurredAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [dbo].[__MarketPilotIdentityMigrationsHistory]
    WHERE [MigrationId] = N'20261212195025_MarketPilotIdentityFoundation'
)
BEGIN
    INSERT INTO [dbo].[__MarketPilotIdentityMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212195025_MarketPilotIdentityFoundation', N'11.0.1');
END;

COMMIT;
GO

