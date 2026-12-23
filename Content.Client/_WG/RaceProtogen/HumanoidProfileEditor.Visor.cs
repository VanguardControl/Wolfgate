using Content.Client._WG.RaceProtogen;
using Content.Client._WG.RaceProtogen.UI;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Visor tab, which only a character whose species has a visor gets.</summary>
public sealed partial class HumanoidProfileEditor
{
    private BoxContainer? _visorTab;
    private WGVisorEditor? _visorEditor;

    /// <summary>Adds or takes away the tab for the character's species, and shows their visor in it.</summary>
    private void UpdateVisor()
    {
        var fits = Profile != null && WGVisorCode.HasVisor(Profile.Species, _prototypeManager, _entManager.ComponentFactory);
        if (fits)
            _visorTab ??= BuildVisorTab();

        if (_visorTab != null && fits != (_visorTab.Parent == TabContainer))
        {
            if (fits)
            {
                TabContainer.AddChild(_visorTab);
                TabContainer.SetTabTitle(_visorTab, Loc.GetString("wg-visor-tab"));
            }
            else
            {
                // The tabs after it move up, so a page from there on would show the wrong one.
                if (TabContainer.CurrentTab >= _visorTab.GetPositionInParent())
                    TabContainer.CurrentTab = 0;
                TabContainer.RemoveChild(_visorTab);
            }

            RefreshCreatorTabs();
        }

        if (fits)
            _visorEditor?.SetVisor(Profile!.Visor, Profile.Appearance.SkinColor, Profile.BodyRig != null);
    }

    private BoxContainer? BuildVisorTab()
    {
        if (!_prototypeManager.TryIndex(Profile!.Species, out SpeciesPrototype? species)
            || !_prototypeManager.TryIndex(species.Prototype, out var body)
            || !body.TryComp<WGProtogenVisorComponent>(out var visor, _entManager.ComponentFactory)
            || !_prototypeManager.TryIndex(visor.Head, out var head))
            return null;

        _visorEditor = new WGVisorEditor(head) { Name = "VisorEditor" };
        _visorEditor.OnChanged += SetVisor;
        _visorEditor.OnPreview += _ =>
        {
            ShowVisorMood();
            ReloadProfilePreview();
        };
        return new BoxContainer
        {
            Name = "VisorTab",
            Orientation = LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children = { _visorEditor },
        };
    }

    private void SetVisor(string visor)
    {
        if (Profile == null || Profile.Visor == visor)
            return;

        Profile = Profile.WithVisor(visor);
        SetDirty();
    }

    /// <summary>Puts the mood that is being edited on the preview.</summary>
    private void ShowVisorMood()
    {
        if (_visorEditor != null && _visorTab?.Parent != null)
            _entManager.System<WGProtogenVisorSystem>().Preview(PreviewDummy, _visorEditor.Mood);
    }
}
