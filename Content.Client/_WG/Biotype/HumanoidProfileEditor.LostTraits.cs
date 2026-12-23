using System.Linq;
using Content.Client._WG.Biotype.UI;
using Content.Shared._WG.Biotype;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>
/// Tells the player, once for a character, that a trait it was saved with is closed to its biotype by now and has come
/// off, and what that does to their trait points.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private readonly List<ProtoId<TraitPrototype>> _lostTraits = new();
    private int? _lostTraitSlot;
    private WGLostTraitWindow? _lostTraitWindow;

    private void InitializeLostTraits()
    {
        // The lobby loads the character into the editor before the player opens it.
        OnVisibilityChanged += _ =>
        {
            if (VisibleInTree)
                ShowLostTraits();
            else
                _lostTraitWindow?.Close();
        };
    }

    /// <summary>Remembers which of the traits just taken off the saved character still had.</summary>
    private void NoteLostTraits(List<ProtoId<TraitPrototype>> removed)
    {
        if (SavedProfile() is not { } saved)
            return;

        var lost = removed
            .Where(id => _prototypeManager.TryIndex(id, out var trait) && WGBiotypeGates.TraitKept(trait, saved, _prototypeManager))
            .ToList();
        if (lost.Count == 0)
            return;

        _lostTraits.Clear();
        _lostTraits.AddRange(lost);
        _lostTraitSlot = CharacterSlot;
        ShowLostTraits();
    }

    private void ShowLostTraits()
    {
        if (_lostTraits.Count == 0 || Profile == null || !VisibleInTree)
            return;

        var lost = _lostTraits.ToList();
        _lostTraits.Clear();
        if (_lostTraitSlot is not { } slot || slot != CharacterSlot || !_controller.TellLostTraits(slot))
            return;

        _lostTraitWindow ??= new WGLostTraitWindow();
        _lostTraitWindow.ShowFor(Profile, lost, _prototypeManager);
    }
}
