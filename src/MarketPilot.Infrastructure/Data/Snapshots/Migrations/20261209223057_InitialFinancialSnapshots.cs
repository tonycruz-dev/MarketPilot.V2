using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketPilot.Infrastructure.Data.Snapshots.Migrations;

/// <inheritdoc />
public partial class _20261209223057_InitialFinancialSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "dbo");

        migrationBuilder.CreateTable(
            name: "V2BrokerProviders",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Key = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2BrokerProviders", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "V2TradingInstruments",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ProviderKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Symbol = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                AssetClass = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                QuoteCurrency = table.Column<string>(type: "char(3)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2TradingInstruments", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "V2BrokerAccounts",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BrokerProviderId = table.Column<int>(type: "int", nullable: false),
                AccountKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Currency = table.Column<string>(type: "char(3)", nullable: false),
                IncludedInPortfolio = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2BrokerAccounts", x => x.Id);
                table.ForeignKey(
                    name: "FK_V2BrokerAccounts_V2BrokerProviders_BrokerProviderId",
                    column: x => x.BrokerProviderId,
                    principalSchema: "dbo",
                    principalTable: "V2BrokerProviders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "V2CollectionRuns",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BrokerProviderId = table.Column<int>(type: "int", nullable: false),
                StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                AccountCount = table.Column<int>(type: "int", nullable: false),
                PositionCount = table.Column<int>(type: "int", nullable: false),
                SafeSummary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2CollectionRuns", x => x.Id);
                table.ForeignKey(
                    name: "FK_V2CollectionRuns_V2BrokerProviders_BrokerProviderId",
                    column: x => x.BrokerProviderId,
                    principalSchema: "dbo",
                    principalTable: "V2BrokerProviders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "V2AccountSnapshots",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BrokerAccountId = table.Column<int>(type: "int", nullable: false),
                CollectionRunId = table.Column<long>(type: "bigint", nullable: false),
                CollectedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                BrokerObservedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                CollectionHourUtc = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                Currency = table.Column<string>(type: "char(3)", nullable: false),
                Balance = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                Nav = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                RealizedPlLifetime = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                RealizedPlSinceReset = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                UnrealizedPl = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                MarginUsed = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                MarginAvailable = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                PositionValue = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                FinancingLifetime = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                Equity = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                Cash = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                BuyingPower = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                CryptoBuyingPower = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                DailyUnrealizedPl = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                HasMissingFields = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2AccountSnapshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_V2AccountSnapshots_V2BrokerAccounts_BrokerAccountId",
                    column: x => x.BrokerAccountId,
                    principalSchema: "dbo",
                    principalTable: "V2BrokerAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_V2AccountSnapshots_V2CollectionRuns_CollectionRunId",
                    column: x => x.CollectionRunId,
                    principalSchema: "dbo",
                    principalTable: "V2CollectionRuns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "V2CollectionErrors",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CollectionRunId = table.Column<long>(type: "bigint", nullable: false),
                BrokerAccountId = table.Column<int>(type: "int", nullable: true),
                OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                Category = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                SafeMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2CollectionErrors", x => x.Id);
                table.ForeignKey(
                    name: "FK_V2CollectionErrors_V2BrokerAccounts_BrokerAccountId",
                    column: x => x.BrokerAccountId,
                    principalSchema: "dbo",
                    principalTable: "V2BrokerAccounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_V2CollectionErrors_V2CollectionRuns_CollectionRunId",
                    column: x => x.CollectionRunId,
                    principalSchema: "dbo",
                    principalTable: "V2CollectionRuns",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "V2PositionSnapshots",
            schema: "dbo",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                AccountSnapshotId = table.Column<long>(type: "bigint", nullable: false),
                TradingInstrumentId = table.Column<int>(type: "int", nullable: false),
                Currency = table.Column<string>(type: "char(3)", nullable: false),
                LongQuantity = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                ShortQuantity = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                Quantity = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                QuantityAvailable = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                CurrentPrice = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                LongAveragePrice = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                ShortAveragePrice = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                AverageEntryPrice = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                MarketValue = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                CostBasis = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                UnrealizedPl = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                RealizedPlLifetime = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                UnrealizedPlPercent = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                DailyUnrealizedPl = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                MarginUsed = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                Financing = table.Column<decimal>(type: "decimal(28,10)", nullable: true),
                DataQualityFlags = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_V2PositionSnapshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_V2PositionSnapshots_V2AccountSnapshots_AccountSnapshotId",
                    column: x => x.AccountSnapshotId,
                    principalSchema: "dbo",
                    principalTable: "V2AccountSnapshots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_V2PositionSnapshots_V2TradingInstruments_TradingInstrumentId",
                    column: x => x.TradingInstrumentId,
                    principalSchema: "dbo",
                    principalTable: "V2TradingInstruments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_V2AccountSnapshots_BrokerAccountId_CollectedAtUtc",
            schema: "dbo",
            table: "V2AccountSnapshots",
            columns: new[] { "BrokerAccountId", "CollectedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_V2AccountSnapshots_CollectionRunId",
            schema: "dbo",
            table: "V2AccountSnapshots",
            column: "CollectionRunId");

        migrationBuilder.CreateIndex(
            name: "UX_V2AccountSnapshot_AccountHour",
            schema: "dbo",
            table: "V2AccountSnapshots",
            columns: new[] { "BrokerAccountId", "CollectionHourUtc" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_V2BrokerAccounts_BrokerProviderId_AccountKey",
            schema: "dbo",
            table: "V2BrokerAccounts",
            columns: new[] { "BrokerProviderId", "AccountKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_V2BrokerProviders_Key",
            schema: "dbo",
            table: "V2BrokerProviders",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_V2CollectionErrors_BrokerAccountId",
            schema: "dbo",
            table: "V2CollectionErrors",
            column: "BrokerAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_V2CollectionErrors_CollectionRunId_OccurredAtUtc",
            schema: "dbo",
            table: "V2CollectionErrors",
            columns: new[] { "CollectionRunId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_V2CollectionRuns_BrokerProviderId_StartedAtUtc",
            schema: "dbo",
            table: "V2CollectionRuns",
            columns: new[] { "BrokerProviderId", "StartedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_V2PositionSnapshots_TradingInstrumentId",
            schema: "dbo",
            table: "V2PositionSnapshots",
            column: "TradingInstrumentId");

        migrationBuilder.CreateIndex(
            name: "UX_V2PositionSnapshot_AccountInstrument",
            schema: "dbo",
            table: "V2PositionSnapshots",
            columns: new[] { "AccountSnapshotId", "TradingInstrumentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_V2TradingInstruments_ProviderKey_Symbol",
            schema: "dbo",
            table: "V2TradingInstruments",
            columns: new[] { "ProviderKey", "Symbol" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "V2CollectionErrors",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2PositionSnapshots",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2AccountSnapshots",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2TradingInstruments",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2BrokerAccounts",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2CollectionRuns",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "V2BrokerProviders",
            schema: "dbo");
    }
}
