using System.Globalization;

namespace CaseOpener.Models;

/// <summary>A country the store has its own prices for. <see cref="PriceFactor"/> multiplies the base case price.</summary>
public sealed record CountryInfo(string Code, string Name, double PriceFactor)
{
    /// <summary>The flag as two regional-indicator letters (Windows shows them as letters, phones as a flag).</summary>
    public string Flag => Code.Length == 2 && Code.All(char.IsAsciiLetter)
        ? string.Concat(Code.ToUpperInvariant().Select(c => char.ConvertFromUtf32(0x1F1E6 + (c - 'A'))))
        : "🌐";

    public string Display => $"{Flag} {Name}";

    public string PriceNote
    {
        get
        {
            var percent = (int)Math.Round((PriceFactor - 1) * 100);
            return percent switch
            {
                0 => "standard prices",
                > 0 => $"prices +{percent}%",
                _ => $"prices −{-percent}%"
            };
        }
    }
}

public static class CountryCatalog
{
    /// <summary>Countries with their own price level (sample data). Everything else is "Other" at the standard price.</summary>
    public static IReadOnlyList<CountryInfo> All { get; } = new[]
    {
        new CountryInfo("UA", "Ukraine", 0.70),
        new CountryInfo("PL", "Poland", 0.85),
        new CountryInfo("TR", "Türkiye", 0.60),
        new CountryInfo("BR", "Brazil", 0.65),
        new CountryInfo("IN", "India", 0.55),
        new CountryInfo("US", "United States", 1.00),
        new CountryInfo("CA", "Canada", 1.00),
        new CountryInfo("JP", "Japan", 1.05),
        new CountryInfo("DE", "Germany", 1.10),
        new CountryInfo("FR", "France", 1.10),
        new CountryInfo("GB", "United Kingdom", 1.15),
        new CountryInfo("CH", "Switzerland", 1.30)
    };

    public static CountryInfo Other { get; } = new("ZZ", "Other country", 1.00);

    /// <summary>The catalogue entry for a code, or a standard-price entry named after the country (or "Other").</summary>
    public static CountryInfo Find(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Other;
        code = code.Trim().ToUpperInvariant();

        var known = All.FirstOrDefault(c => c.Code == code);
        if (known is not null) return known;

        try { return new CountryInfo(code, new RegionInfo(code).EnglishName, 1.00); }
        catch (ArgumentException) { return Other; }
    }
}
