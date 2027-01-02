using Content.Server._ES.TileFires;
using Content.Server._Goobstation.Temperature;
using Content.Server._NF.BountyContracts;
using Content.Server._WG.Numob;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Remade.Pack;
using Content.Server._WG.Remade.Prey;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Autodoc;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Botany.Systems;
using Content.Server.Charges.Systems;
using Content.Server.Gravity;
using Content.Server.Light.EntitySystems;
using Content.Server.Morgue;
using Content.Server.Power.EntitySystems;
using Content.Server.Spreader;
using Content.Server.Telephone;
using Content.Server.Temperature.Systems;
using Robust.Server.GameObjects;

namespace Content.Server._WG.TickSchedule;

/// <summary>
/// The systems that needn't update every tick, and how many ticks there are from one update to the next. The module's
/// README says what may go in.
/// </summary>
public static class WGTickSchedule
{
    public static readonly (Type System, int Ticks)[] Systems =
    [
        // These do the same work at every update, scaled by the time that went by, so fewer updates save most of it.
        (typeof(UserInterfaceSystem), 4), // closes the windows of people who walked off
        (typeof(WGCrewSeatSystem), 4),
        (typeof(HandheldLightSystem), 4), // battery drain
        (typeof(PowerChargeSystem), 4),
        (typeof(EntityHeaterSystem), 4),
        (typeof(ExpendableLightSystem), 4),
        (typeof(TelephoneSystem), 4),
        (typeof(GravityGeneratorSystem), 8), // only its light
        (typeof(EmergencyLightSystem), 8), // battery charge and drain
        (typeof(MorgueSystem), 8),
        (typeof(KillOnOverheatSystem), 8),

        // These look for entities whose timer ran out. The comment has the shortest one.
        (typeof(MobMoraleSystem), 2), // 0.25 s
        (typeof(WolfmedConsciousnessSystem), 4), // 0.5 s
        (typeof(MobPackSystem), 4), // 0.5 s
        (typeof(MobPullBackSystem), 4), // 0.5 s
        (typeof(MobLurkSystem), 4), // 0.5 s
        (typeof(WGRemadeStalkSystem), 4), // 0.5 s
        (typeof(AutodocSystem), 4), // 0.9 s
        (typeof(SpreaderSystem), 4), // 1 s
        (typeof(ChargesSystem), 4), // 1 s
        (typeof(WGRemadePreySystem), 4), // 1 s
        (typeof(PlantHolderSystem), 4), // 3 s, and 8 ticks would slow growth by 5%
        (typeof(MobLightsSystem), 8), // 2 s
        (typeof(WGChassisFilterSystem), 8), // 2 s
        (typeof(BountyContractSystem), 8), // 20 s
        (typeof(WGRemadeVoiceSystem), 8), // 25 s
        (typeof(ESTileFireSystem), 8), // 6 min
    ];
}
