using Content.Shared._WG.AdBeacon;
using Robust.Shared.Configuration;

namespace Content.Client._WG.AdBeacon;

/// <summary>Switches the player's Block Ads for PDAs, and switches it off again once its time is up.</summary>
public sealed partial class WGBlockAdsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, WGAdBeaconCVars.BlockAds, OnBlockAdsChanged, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_cfg.GetCVar(WGAdBeaconCVars.BlockAds) && UnixSecondsNow() >= _cfg.GetCVar(WGAdBeaconCVars.BlockAdsUntil))
            SetBlocked(false);
    }

    /// <summary>Switches Block Ads and saves it with the player's settings.</summary>
    public void SetBlocked(bool blocked)
    {
        _cfg.SetCVar(WGAdBeaconCVars.BlockAds, blocked);
        _cfg.SaveToFile();
    }

    private void OnBlockAdsChanged(bool blocked)
    {
        if (!blocked)
            _cfg.SetCVar(WGAdBeaconCVars.BlockAdsUntil, 0L);
        else if (_cfg.GetCVar(WGAdBeaconCVars.BlockAdsUntil) == 0L)
            _cfg.SetCVar(WGAdBeaconCVars.BlockAdsUntil, UnixSecondsNow() + (long) WGAdBeaconCVars.BlockAdsDuration.TotalSeconds);
    }

    private static long UnixSecondsNow()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
