using Content.Server._WG.BloodChemistry;
using Content.Server._WG.RaceShadekin.DuskLamp;
using Content.Shared._Starlight.Shadekin;

namespace Content.Server._WG.RaceShadekin;

/// <summary>What the Shadekin's own light check asks for: how bright a place feels to one beyond what the lamps add up to.</summary>
public sealed partial class WGShadekinShadeSystem : EntitySystem
{
    [Dependency] private WGBloodChemistrySystem _blood = default!;
    [Dependency] private WGDuskLampSystem _dusk = default!;

    /// <summary>The light level a Shadekin feels, from the one the lamps around it give. Open daylight is Annoying at least.</summary>
    public ShadekinState Felt(EntityUid uid, ShadekinState lamps)
    {
        return lamps < ShadekinState.Annoying && _blood.Daylit(uid) ? ShadekinState.Annoying : lamps;
    }

    /// <summary>What a dusk lamp counts as wherever it reaches, instead of its light being added up, or null for any other light.</summary>
    public float? DuskExposure(EntityUid light)
    {
        return _dusk.Exposure(light);
    }
}
