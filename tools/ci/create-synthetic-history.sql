-- CI-only fixture. Creates synthetic, non-sensitive rows in a fresh disposable LocalDB.
-- Refuses to replace an existing database. Never run against a developer or production database.
IF DB_ID(N'MarketPilot_CI_Synthetic') IS NOT NULL
    THROW 51000, 'CI history fixture already exists; refusing to overwrite it.', 1;
CREATE DATABASE [MarketPilot_CI_Synthetic];
GO
USE [MarketPilot_CI_Synthetic];
GO
CREATE SCHEMA [synthetic_legacy];
GO
CREATE TABLE [synthetic_legacy].[DailyFinancials]
(
    [Id] int NOT NULL PRIMARY KEY,
    [AccountId] nvarchar(100) NULL,
    [AccountName] nvarchar(100) NULL,
    [Instruments] nvarchar(100) NULL,
    [Image] nvarchar(500) NULL
);
CREATE TABLE [synthetic_legacy].[AccountDisplays]
(
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [AccountName] nvarchar(100) NULL,
    [Image] nvarchar(500) NULL,
    [KeyDateTime] nvarchar(100) NULL,
    [AccountId] nvarchar(100) NULL,
    [AccountNum] nvarchar(100) NULL,
    [AccountTime] nvarchar(100) NULL,
    [CurrentDate] datetime2(7) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL,
    [DailyFinancialId] int NOT NULL,
    CONSTRAINT [FK_AccountDisplays_DailyFinancials] FOREIGN KEY ([DailyFinancialId]) REFERENCES [synthetic_legacy].[DailyFinancials]([Id])
);
CREATE TABLE [synthetic_legacy].[AccountDisplayCryptos]
(
    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [AccountName] nvarchar(100) NULL,
    [Image] nvarchar(500) NULL,
    [KeyDateTime] nvarchar(100) NULL,
    [AccountId] nvarchar(100) NULL,
    [AccountNum] nvarchar(100) NULL,
    [AccountTime] nvarchar(100) NULL,
    [DisplayName] nvarchar(100) NULL,
    [CurrentDate] datetime2(7) NOT NULL,
    [TotalAmount] decimal(18,2) NOT NULL
);
INSERT INTO [synthetic_legacy].[DailyFinancials] ([Id],[AccountId],[AccountName],[Instruments]) VALUES
(1,N'ci-1',N'Synthetic OANDA 1',N'US30_USD'),(2,N'ci-2',N'Synthetic OANDA 2',N'SPX500_USD'),
(3,N'ci-3',N'Synthetic OANDA 3',N'NAS100_USD'),(4,N'ci-4',N'Synthetic OANDA 4',N'AU200_AUD'),
(5,N'ci-5',N'Synthetic OANDA 5',N'EU50_EUR'),(6,N'ci-6',N'Synthetic OANDA 6',N'CN50_USD'),
(7,N'ci-7',N'Synthetic OANDA 7',N'JP225_USD'),(8,N'ci-8',N'Synthetic OANDA 8',N'UK100_GBP');
GO
DECLARE @days int = 1073, @base datetime2(0) = '2024-01-01T00:00:00';
WITH Numbers AS
(
    SELECT TOP (15000) CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS n
    FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b
), Specs AS
(
    SELECT * FROM (VALUES
      (1,N'US30_USD',14041),(2,N'SPX500_USD',14040),(3,N'NAS100_USD',14040),(4,N'AU200_AUD',14040),
      (5,N'EU50_EUR',14040),(6,N'CN50_USD',14040),(7,N'JP225_USD',14040),(8,N'UK100_GBP',14040)
    ) AS v(DailyId,Instrument,ObservationCount)
), Generated AS
(
    SELECT s.DailyId, s.Instrument, n.n,
      CASE WHEN s.DailyId=1 AND n.n<=11 THEN DATEADD(minute,n.n,DATEADD(day,368,@base))
           WHEN s.DailyId=1 THEN DATEADD(second,(n.n*137)%86400,
               DATEADD(day,(((n.n-12)%1072)+CASE WHEN ((n.n-12)%1072)>=368 THEN 1 ELSE 0 END),@base))
           ELSE DATEADD(second,(n.n*137)%86400,DATEADD(day,(n.n-1)%@days,@base)) END AS ObservedAt
    FROM Specs s JOIN Numbers n ON n.n<=s.ObservationCount
)
INSERT INTO [synthetic_legacy].[AccountDisplays] ([AccountName],[CurrentDate],[TotalAmount],[DailyFinancialId])
SELECT CONCAT(N'Synthetic account ',DailyId),ObservedAt,CONVERT(decimal(18,2),(n%201)-100),DailyId FROM Generated;
GO
DECLARE @days int = 1073, @base datetime2(0) = '2024-01-01T00:00:00';
WITH Numbers AS
(
    SELECT TOP (14000) CONVERT(int, ROW_NUMBER() OVER (ORDER BY (SELECT NULL))) AS n
    FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b
), Specs AS
(
    SELECT * FROM (VALUES
      (N'Aave',8724),(N'Tether',4222),(N'Bit-Cash',12946),(N'Bitcoin',12946),(N'Polkadot',12946),
      (N'Ethereum',12946),(N'Chainlink',12946),(N'Litecoin',12946),(N'Solana',12946)
    ) AS v(DisplayName,ObservationCount)
), Generated AS
(
    SELECT s.DisplayName,n.n,
      CASE WHEN s.DisplayName=N'Aave' AND n.n<=4 THEN DATEADD(hour,11+n.n,DATEADD(day,624,@base))
           WHEN s.DisplayName=N'Tether' AND n.n<=4 THEN DATEADD(hour,9+n.n,DATEADD(day,624,@base))
           WHEN s.DisplayName=N'Tether' AND n.n=5 THEN DATEADD(hour,20,DATEADD(day,624,@base))
           WHEN s.DisplayName=N'Bitcoin' AND n.n<=2 THEN DATEADD(minute,30*n.n,DATEADD(day,440,@base))
           WHEN s.DisplayName=N'Aave' THEN DATEADD(second,(n.n*97)%86400,DATEADD(day,(((n.n-5)%1072)+CASE WHEN ((n.n-5)%1072)>=624 THEN 1 ELSE 0 END),@base))
           WHEN s.DisplayName=N'Tether' THEN DATEADD(second,(n.n*97)%86400,DATEADD(day,(((n.n-6)%1072)+CASE WHEN ((n.n-6)%1072)>=624 THEN 1 ELSE 0 END),@base))
           WHEN s.DisplayName=N'Bitcoin' THEN DATEADD(second,(n.n*97)%86400,DATEADD(day,(((n.n-3)%1072)+CASE WHEN ((n.n-3)%1072)>=440 THEN 1 ELSE 0 END),@base))
           ELSE DATEADD(second,(n.n*97)%86400,DATEADD(day,(n.n-1)%@days,@base)) END AS ObservedAt
    FROM Specs s JOIN Numbers n ON n.n<=s.ObservationCount
)
INSERT INTO [synthetic_legacy].[AccountDisplayCryptos] ([AccountName],[DisplayName],[CurrentDate],[TotalAmount])
SELECT N'Synthetic Alpaca Paper',DisplayName,ObservedAt,CONVERT(decimal(18,2),(n%201)-100) FROM Generated;
GO
