using Robust.Shared.Configuration;

namespace Content.Shared._WG.AdBeacon;

/// <summary>The price of reaching one ship.</summary>
public static class WGAdPricing
{
    /// <summary>Thalers for one ship, rounded up.</summary>
    public static int Price(string text, float range, WGAdRates rates)
    {
        var price = TextPrice(text, rates) * RangeMultiplier(range, rates);

        // Float error just above a whole price must not add a thaler.
        return (int) Math.Ceiling(Math.Round(price, 3));
    }

    /// <summary>Counts the characters that aren't whitespace.</summary>
    public static int CountCharacters(string text)
    {
        var count = 0;
        foreach (var character in text)
        {
            if (!char.IsWhiteSpace(character))
                count++;
        }

        return count;
    }

    private static double TextPrice(string text, WGAdRates rates)
    {
        var characters = CountCharacters(text);
        var extra = Math.Max(characters - rates.BaseCharacters, 0);
        return (double) (characters - extra) * rates.PerCharacter + (double) extra * rates.PerExtraCharacter;
    }

    private static double RangeMultiplier(float range, WGAdRates rates)
    {
        if (range <= rates.BaseRange || rates.MaxRange <= rates.BaseRange)
            return 1;

        var excess = Math.Min(((double) range - rates.BaseRange) / (rates.MaxRange - rates.BaseRange), 1);
        return 1 + excess * (rates.MaxRangeMultiplier - 1);
    }
}

/// <summary>The rates behind a price.</summary>
public readonly record struct WGAdRates(
    float PerCharacter,
    int BaseCharacters,
    float PerExtraCharacter,
    float BaseRange,
    float MaxRange,
    float MaxRangeMultiplier)
{
    /// <summary>The current rates.</summary>
    public static WGAdRates Read(IConfigurationManager cfg)
    {
        return new WGAdRates(
            cfg.GetCVar(WGAdBeaconCVars.PricePerCharacter),
            cfg.GetCVar(WGAdBeaconCVars.BaseCharacters),
            cfg.GetCVar(WGAdBeaconCVars.PricePerExtraCharacter),
            cfg.GetCVar(WGAdBeaconCVars.ShipRange),
            cfg.GetCVar(WGAdBeaconCVars.ShipRangeMax),
            cfg.GetCVar(WGAdBeaconCVars.ShipRangeMultiplierMax));
    }
}
