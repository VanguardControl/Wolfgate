using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.ImmovableRod;
using Content.Server.Mining;
using Content.Server.Nuke;
using Content.Server.Tesla.Components;
using Content.Shared._WG.Warheads;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Nuke;
using Content.Shared.Singularity.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Holiday.Christmas;

public sealed partial class RandomGiftSystem
{
    /// <summary>The strongest explosion a gift may carry. C-4 is 325, a holy hand grenade 3500.</summary>
    private const float WgMaxExplosion = 500f;

    private static readonly ProtoId<EntityCategoryPrototype> WgDebugCategory = "Debug";
    private static readonly ProtoId<AccessGroupPrototype> WgAllAccess = "AllAccess";

    /// <summary>Whole words of a PascalCase ID that mark staff and test entities; "Testicles" and "Administration" pass.</summary>
    private static readonly Regex WgStaffId = new("Debug|[Aa]dmin(?![a-z])|[Aa]dmeme|Test(ing)?(?![a-z])|Sandbox");

    private static readonly Regex WgStaffSuffix =
        new(@"\b(debug|admin|adm[ei]me|test|testing|sandbox)\b", RegexOptions.IgnoreCase);

    /// <summary>What wrecks a station by being there, or arms something that does.</summary>
    private static readonly Type[] WgStationKillers =
    {
        typeof(ImmovableRodComponent),
        typeof(MeteorComponent),
        typeof(NukeComponent),
        typeof(NukeDiskComponent),
        typeof(SingularityComponent),
        typeof(TeslaEnergyBallComponent),
        typeof(WGWarheadComponent),
    };

    /// <summary>
    /// Whether a random gift may hold this: nothing marked for staff or testing by its ID, suffix or category, no
    /// all-access card, and nothing that can wreck a station.
    /// </summary>
    private bool WgGiftable(EntityPrototype proto)
    {
        if (WgStaffId.IsMatch(proto.ID)
            || proto.SetSuffix is { } suffix && WgStaffSuffix.IsMatch(suffix)
            || proto.Categories.Any(category => category.ID == WgDebugCategory.Id))
            return false;

        if (proto.TryComp<AccessComponent>(out var access, Factory))
        {
            foreach (var group in access.Groups)
            {
                if (group == WgAllAccess)
                    return false;
            }
        }

        if (proto.TryComp<ExplosiveComponent>(out var explosive, Factory) && explosive.TotalIntensity > WgMaxExplosion)
            return false;

        return !WgStationKillers.Any(type => proto.HasComp(type, Factory));
    }

    /// <summary>Every entity a random gift can hold: items only, or with insane mode anything.</summary>
    public IReadOnlyList<string> WgGiftPool(bool insane)
    {
        return insane ? _possibleGiftsUnsafe : _possibleGiftsSafe;
    }
}
