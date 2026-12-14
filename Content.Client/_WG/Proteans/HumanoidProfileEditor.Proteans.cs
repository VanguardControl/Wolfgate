using Content.Client._WG.Proteans;
using Content.Shared._WG.Proteans;

namespace Content.Client.Lobby.UI;

/// <summary>A Protean's accent colour and puddle look, shown for that species only; it also sets up the Bonded suit tab.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGProteanLookPicker _proteanLook = default!;

    private void InitializeProteanLook()
    {
        _proteanLook = new WGProteanLookPicker();
        _proteanLook.OnAccentChanged += accent =>
        {
            if (Profile == null || Profile.ProteanAccent == accent)
                return;

            Profile = Profile.WithProteanAccent(accent);
            SetDirty();
        };
        _proteanLook.OnPuddleChanged += puddle =>
        {
            if (Profile == null || Profile.ProteanPuddle == puddle)
                return;

            Profile = Profile.WithProteanPuddle(puddle);
            SetDirty();
        };
        ProteanLookContainer.AddChild(_proteanLook);
        InitializeBondedSuit();
    }

    private void UpdateProteanLook()
    {
        ProteanLookContainer.Visible = Profile?.Species == WGProteanSystem.Species;
        _proteanLook.SetLook(Profile?.ProteanAccent, Profile?.ProteanPuddle ?? WGProteanPuddle.Slime);
        UpdateBondedSuit();
    }
}
