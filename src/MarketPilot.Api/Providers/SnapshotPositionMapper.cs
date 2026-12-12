using MarketPilot.Core.Financial;
using MarketPilot.Infrastructure.Data.Snapshots;

namespace MarketPilot.Api.Providers;

public static class SnapshotPositionMapper
{
    public static PositionSnapshot FromAlpaca(AlpacaPositionSnapshot source, int instrumentId, string currency)
    {
        var quality = PositionDataQualityFlags.None;
        if (source.AverageEntryPrice == 0m) quality |= PositionDataQualityFlags.AverageEntryPriceZero | PositionDataQualityFlags.EconomicReturnUnverified;
        if (source.CostBasis == 0m) quality |= PositionDataQualityFlags.CostBasisZero | PositionDataQualityFlags.EconomicReturnUnverified;
        if (source.CurrentPrice is null || source.MarketValue is null || source.Quantity is null ||
            source.AverageEntryPrice is null || source.CostBasis is null || source.UnrealizedPl is null ||
            source.UnrealizedPlPercent is null || source.DailyUnrealizedPl is null)
            quality |= PositionDataQualityFlags.FinancialFieldMissing;
        return new PositionSnapshot
        {
            TradingInstrumentId = instrumentId, Currency = currency, Quantity = source.Quantity,
            QuantityAvailable = source.QuantityAvailable, CurrentPrice = source.CurrentPrice,
            AverageEntryPrice = source.AverageEntryPrice, MarketValue = source.MarketValue,
            CostBasis = source.CostBasis, UnrealizedPl = source.UnrealizedPl,
            UnrealizedPlPercent = source.UnrealizedPlPercent, DailyUnrealizedPl = source.DailyUnrealizedPl,
            DataQualityFlags = (int)quality
        };
    }

    public static PositionSnapshot FromOanda(OandaPositionSnapshot source, int instrumentId, string currency) => new()
    {
        TradingInstrumentId = instrumentId, Currency = currency, LongQuantity = source.LongUnits,
        ShortQuantity = source.ShortUnits, LongAveragePrice = source.LongAveragePrice,
        ShortAveragePrice = source.ShortAveragePrice, UnrealizedPl = source.UnrealizedPl,
        RealizedPlLifetime = source.RealizedPlLifetime, MarginUsed = source.MarginUsed,
        Financing = source.Financing,
        DataQualityFlags = source.UnrealizedPl is null || source.LongUnits is null || source.ShortUnits is null ||
            source.LongAveragePrice is null || source.ShortAveragePrice is null || source.RealizedPlLifetime is null ||
            source.MarginUsed is null || source.Financing is null
                ? (int)PositionDataQualityFlags.FinancialFieldMissing : 0
    };
}
