namespace MarketPilot.Core.Financial;

public readonly record struct CurrencyCode
{
    private CurrencyCode(string value) => Value = value;

    public string Value { get; }

    public static CurrencyCode Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length != 3 || value.Any(character => character is < 'A' or > 'Z'))
        {
            throw new ArgumentException("Currency must be a three-letter uppercase ISO code.", nameof(value));
        }

        return new CurrencyCode(value);
    }

    public override string ToString() => Value;
}
