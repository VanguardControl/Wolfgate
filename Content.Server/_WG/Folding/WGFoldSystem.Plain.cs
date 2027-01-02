using Content.Server.Parallax;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Folding;

/// <summary>What counts as plain: a thing that is wholly known by its prototype, its place and its turn.</summary>
public sealed partial class WGFoldSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Components that don't stop a piece being folded. Anything not listed does, so new components are safe by default.</summary>
    private static readonly string[] Plain =
    {
        // What everything has, and how it looks.
        "Transform", "MetaData", "Sprite", "Clickable", "Icon", "IconSmooth", "InteractionOutline", "SunShadowCast",
        "Occluder", "Appearance", "SpriteFade", "DamageVisuals", "WGSmoothLayer", "WGTwofold", "WGFeastLight", "PointLight",
        "AnimationPlayer",
        // What it is to walk into, stand on or shoot at.
        "Fixtures", "Physics", "Pullable", "GravityAffected", "CEZPhysics", "Climbable", "WGHopOver", "Bonkable",
        "WGCrawlTable", "PlaceableSurface", "FootstepModifier", "IsRoof", "WallMount", "Airtight", "BlockWeather",
        "RadiationBlocker", "DeltaPressure", "RequireProjectileTarget", "HitscanDiffractTarget", "ArmorThickness",
        // What breaks, mends or builds it.
        "Damageable", "Destructible", "ExaminableDamage", "Corrodible", "Repairable", "XenoSlashable", "ReceiverXenoClaws",
        "ShipRepairable", "RangedDamageSound", "MeleeSound", "Construction", "NoDeconstruct", "Anchorable", "Rotatable", "RCDDeconstructable",
        "WGHeardBreaking",
        "PlacementReplacement", "RequiresGrid", "XenoConstructionSupport", "FTLSmashImmune", "SprayPaintable", "Animateable",
        // What it is for.
        "Tag", "StaticPrice", "InteractionPopup", "Strap", "WGCockpitSeat", "WGCloseSeat", "WGCryptShelf", "HealOnBuckle",
        "WolfmedBedHealMarker", "PotentialDeadDrop",
        // Statues that may wake: only those that somebody is near to see it.
        "WGCathedralWatcher",
        "WGCathedralShoes",
    };

    private readonly HashSet<Type> _plain = new();

    private void InitializePlain()
    {
        foreach (var name in Plain)
        {
            // Some are the client's only.
            if (Factory.TryGetRegistration(name, out var registration))
                _plain.Add(registration.Type);
        }
    }

    /// <summary>Whether everything of this prototype can be noted without ever having stood.</summary>
    public bool IsPlain(EntProtoId id)
    {
        if (!_prototypes.TryIndex(id, out var proto))
            return false;

        foreach (var name in proto.Components.Keys)
        {
            if (Factory.TryGetRegistration(name, out var registration) && !_plain.Contains(registration.Type))
                return false;
        }

        return true;
    }

    /// <summary>Whether a piece can be put away and laid again without anybody being able to tell.</summary>
    private bool IsPlain(EntityUid uid, TransformComponent xform)
    {
        var meta = MetaData(uid);
        if (meta.EntityPrototype is not { } proto || xform.ChildCount > 0
            || meta.EntityLastModifiedTick.Value > meta.CreationTick.Value + BiomeSystem.WgPristineSlack
            || meta.EntityName != proto.Name || meta.EntityDescription != proto.Description)
            return false;

        foreach (var component in AllComps(uid))
        {
            if (!_plain.Contains(component.GetType()))
                return false;
        }

        return true;
    }
}
