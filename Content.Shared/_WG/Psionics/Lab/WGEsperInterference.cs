namespace Content.Shared._WG.Psionics.Lab;

/// <summary>What each interference setting does to an Esper, the same for the server's rules and the client's readouts.</summary>
public static class WGEsperInterference
{
    /// <summary>Whether a power may still be used under a setting. Going still is not a power, so nothing takes it away.</summary>
    public static bool Allows(WGEsperInterferenceLevel level, WGPsionicPowerPrototype power)
    {
        if (power.ID == WGPsionics.BeStill)
            return true;

        if (power.ID == WGPsionics.Overdraw)
            return CanBorrow(level);

        return level switch
        {
            WGEsperInterferenceLevel.Silence => false,
            WGEsperInterferenceLevel.Suppress => power.Page != WGPsionicPage.Keystone && power.Depth <= 1,
            _ => true,
        };
    }

    /// <summary>Holds a power costs on top of its own price. Free powers stay free.</summary>
    public static int ExtraCost(WGEsperInterferenceLevel level, WGPsionicPowerPrototype power)
    {
        return level == WGEsperInterferenceLevel.Dampen && power.Cost > 0 ? 1 : 0;
    }

    /// <summary>Whether Overdraw can still borrow.</summary>
    public static bool CanBorrow(WGEsperInterferenceLevel level)
    {
        return level < WGEsperInterferenceLevel.Suppress;
    }

    /// <summary>The least a field reading's interference can show, 0 to 100: what a generator adds to the meter.</summary>
    public static int Floor(WGEsperInterferenceLevel level)
    {
        return level switch
        {
            WGEsperInterferenceLevel.Dampen => 45,
            WGEsperInterferenceLevel.Suppress => 80,
            WGEsperInterferenceLevel.Silence => 100,
            _ => 0,
        };
    }

    /// <summary>The last part of a Fluent key for a setting: off, dampen, suppress or silence.</summary>
    public static string Key(WGEsperInterferenceLevel level)
    {
        return level.ToString().ToLowerInvariant();
    }
}
