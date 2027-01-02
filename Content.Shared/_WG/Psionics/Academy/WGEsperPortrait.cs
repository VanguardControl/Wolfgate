using System.Linq;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Academy;

/// <summary>A photograph of somebody's face, as little of their character as it takes to draw one.</summary>
[Serializable, NetSerializable]
public sealed class WGEsperPortrait
{
    private static readonly HashSet<HumanoidVisualLayers> Head =
        HumanoidVisualLayersExtension.Sublayers(HumanoidVisualLayers.Head).Append(HumanoidVisualLayers.Special).ToHashSet();

    public string Species = string.Empty;
    public Sex Sex;
    public HumanoidCharacterAppearance Appearance = new();
    public bool MismatchedParts;
    public List<CustomMarking> CustomMarkings = new();
    public string? BodyRig;

    /// <summary>Takes one of a character. Nothing below the head is kept, or worn over or under clothing.</summary>
    public static WGEsperPortrait Of(HumanoidCharacterProfile character, MarkingManager markings)
    {
        return new WGEsperPortrait
        {
            Species = character.Species,
            Sex = character.Sex,
            Appearance = character.Appearance.WithMarkings(character.Appearance.Markings
                .Where(m => markings.TryGetMarking(m, out var marking) && Head.Contains(marking.BodyPart))
                .ToList()),
            MismatchedParts = character.MismatchedParts,
            CustomMarkings = character.CustomMarkings
                .Where(m => m.Placement is CustomMarkingPlacement.Behind or CustomMarkingPlacement.Skin or CustomMarkingPlacement.Hair)
                .ToList(),
            BodyRig = character.BodyRig,
        };
    }

    /// <summary>A character who has this face and is otherwise nobody.</summary>
    public HumanoidCharacterProfile Sitter()
    {
        return HumanoidCharacterProfile.DefaultWithSpecies(Species)
            .WithSex(Sex)
            .WithCharacterAppearance(Appearance)
            .WithMismatchedParts(MismatchedParts)
            .WithCustomMarkings(CustomMarkings)
            .WithBodyRig(BodyRig);
    }
}
