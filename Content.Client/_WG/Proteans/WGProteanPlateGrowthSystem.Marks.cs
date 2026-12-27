using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.MarkingGlow;
using Content.Shared._WG.Proteans;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._WG.Proteans;

// The Protean's ears, horns and tail coming through its plates. They are read off the Protean itself, which everyone who
// sees its host is sent, as it is only inside a container on them.
public sealed partial class WGProteanPlateGrowthSystem
{
    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private WGProteanVisualsSystem _visuals = default!;

    private const string HeadPlate = "head";
    private const string ChestPlate = "outerClothing";

    /// <summary>
    /// Adds the markings that belong over this plate: ears and horns over the helmet, a tail over the chestplate. A bonded
    /// Protean shows none, nor does one with a custom body, which has no markings drawn on it.
    /// </summary>
    private void AddMarks(Entity<SpriteComponent?> sprite, WGProteanPlateGrowthComponent growth, string slot, HashSet<string> revealed)
    {
        ForgetMarks(growth);
        growth.MarksVersion = VersionOf(growth.Protean);

        // A plate that isn't drawn, under a cover, has nothing coming through it.
        if (slot is not (HeadPlate or ChestPlate) || revealed.Count == 0 || HasComp<WGProteanBondedComponent>(growth.Protean))
            return;

        if (!TryComp(growth.Protean, out HumanoidAppearanceComponent? body) || body.BodyRig != null)
            return;

        foreach (var worn in body.MarkingSet.Markings.Values)
        {
            foreach (var marking in worn)
            {
                if (marking.Visible && _markings.TryGetMarking(marking, out var prototype) && PlateOf(prototype.BodyPart) == slot)
                    AddMark(sprite, growth, body, prototype, marking, revealed);
            }
        }
    }

    /// <summary>The plate a body part's markings come through, or null for one whose markings stay under.</summary>
    private static string? PlateOf(HumanoidVisualLayers part)
    {
        return part switch
        {
            HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.HeadSide => HeadPlate,
            HumanoidVisualLayers.Tail or HumanoidVisualLayers.TailBehind or HumanoidVisualLayers.TailOversuit => ChestPlate,
            _ => null,
        };
    }

    private void AddMark(Entity<SpriteComponent?> sprite,
        WGProteanPlateGrowthComponent growth,
        HumanoidAppearanceComponent body,
        MarkingPrototype prototype,
        Marking marking,
        HashSet<string> revealed)
    {
        var glows = _cfg.GetCVar(MarkingGlowCVars.Enabled) && MarkingGlowRules.Glows(body.MarkingGlow, prototype);
        var colours = prototype.ResolveLinkedColors(marking.MarkingColors);
        for (var i = 0; i < prototype.Sprites.Count; i++)
        {
            if (prototype.Sprites[i] is not SpriteSpecifier.Rsi art)
                continue;

            var key = $"wg-protean-mark-{prototype.ID}-{art.RsiState}";
            if (!revealed.Add(key))
                continue;

            var part = prototype.BodyPart;
            if (prototype.Layering != null
                && prototype.Layering.TryGetValue(art.RsiState, out var name)
                && Enum.TryParse<HumanoidVisualLayers>(name, out var moved))
                part = moved;

            var index = _sprite.AddLayer(sprite, art, IndexOf(sprite, part));
            _sprite.LayerMapSet(sprite, key, index);
            _sprite.LayerSetColor(sprite, index, i < colours.Count ? colours[i] : Color.White);

            // As on the body it is from, oversized art is fitted to the largest frame.
            var scale = CharacterFrame.Layer(art.RsiPath).LayerScale;
            if (scale < 1f)
                _sprite.LayerSetScale(sprite, index, new Vector2(scale));

            string? shader = null;
            if (glows || prototype.LayerShaders?.TryGetValue(art.RsiState, out shader) == true && shader == SpriteSystem.UnshadedId.Id
                || prototype.Shader == SpriteSystem.UnshadedId.Id)
                sprite.Comp!.LayerSetShader(index, SpriteSystem.UnshadedId.Id);

            _bodies.FollowBody(sprite, key, PlateOf(prototype.BodyPart) == HeadPlate ? BodyRigAnchorSlot.Head : BodyRigAnchorSlot.Belt);
            growth.Marks.Add((key, growth.Wearer == growth.Protean ? $"{prototype.ID}-{art.RsiState}" : null));
        }
    }

    /// <summary>
    /// Where a marking goes in the wearer's layers: behind the body, over any tail of their own there, or over everything they
    /// wear up to a helmet cover. Null for the top.
    /// </summary>
    private int? IndexOf(Entity<SpriteComponent?> sprite, HumanoidVisualLayers part)
    {
        int index;
        if (part == HumanoidVisualLayers.TailBehind)
        {
            return _sprite.LayerMapTryGet(sprite, GenitalVisualLayers.Behind, out index, false)
                   || _sprite.LayerMapTryGet(sprite, HumanoidVisualLayers.Chest, out index, false)
                ? index
                : 0;
        }

        return _sprite.LayerMapTryGet(sprite, "helmetcover", out index, false) ? index : null;
    }

    /// <summary>
    /// Keeps the marks drawn as part of the Protean, and notices when it changes them or first comes into view. On its own body
    /// each shows only while the plate hides the one it repeats.
    /// </summary>
    private void UpdateMarks(Entity<SpriteComponent?> sprite, WGProteanPlateGrowthComponent growth)
    {
        if (VersionOf(growth.Protean) != growth.MarksVersion && !HasComp<WGProteanBondedComponent>(growth.Protean))
        {
            growth.MarksVersion = VersionOf(growth.Protean);
            growth.Stale = true;
        }

        if (growth.Marks.Count == 0 || !TryComp(growth.Protean, out WGProteanComponent? protean))
            return;

        foreach (var (key, own) in growth.Marks)
        {
            _visuals.TreatAs(sprite, key, (growth.Protean, protean));
            if (own != null && _sprite.LayerMapTryGet(sprite, key, out var index, false))
                _sprite.LayerSetVisible(sprite, index, !(_sprite.TryGetLayer(sprite, own, out var under, false) && under.Visible));
        }
    }

    private int VersionOf(EntityUid protean)
    {
        return CompOrNull<WGProteanVisualsComponent>(protean)?.Version ?? 0;
    }

    /// <summary>Lets go of the marks. Their layers go with the plate's.</summary>
    private void ForgetMarks(WGProteanPlateGrowthComponent growth)
    {
        foreach (var (key, _) in growth.Marks)
        {
            _bodies.Unfollow(growth.Wearer, key);
        }

        growth.Marks.Clear();
    }
}
