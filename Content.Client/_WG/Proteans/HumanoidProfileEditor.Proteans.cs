using Content.Client._WG.Proteans;
using Content.Shared._WG.Proteans;

namespace Content.Client.Lobby.UI;

/// <summary>
/// A Protean's look, accent colour and puddle with the dolls that show them, for that species only. It has no eyes, so the
/// Eyes card goes. It also sets up the Bonded suit tab.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private WGProteanLookPicker _proteanLook = default!;

    private void InitializeProteanLook()
    {
        _proteanLook = new WGProteanLookPicker();
        _proteanLook.OnBodyChanged += body =>
        {
            if (Profile == null || Profile.ProteanBody == body)
                return;

            Profile = Profile.WithProteanBody(body);
            ReloadProfilePreview();
        };
        _proteanLook.OnAccentChanged += accent =>
        {
            if (Profile == null || Profile.ProteanAccent == accent)
                return;

            Profile = Profile.WithProteanAccent(accent);
            ReloadProfilePreview();
        };
        _proteanLook.OnPuddleChanged += puddle =>
        {
            if (Profile == null || Profile.ProteanPuddle == puddle)
                return;

            Profile = Profile.WithProteanPuddle(puddle);
            ReloadProfilePreview();
        };
        ProteanLookContainer.AddChild(_proteanLook);
        InitializeBondedSuit();
    }

    private void UpdateProteanLook()
    {
        var protean = Profile?.Species == WGProteanSystem.Species;
        ProteanLookContainer.Visible = protean;
        EyeCard.Visible = !protean;
        _proteanLook.SetLook(Profile?.ProteanBody ?? WGProteanBody.Pot, Profile?.ProteanAccent, Profile?.ProteanPuddle ?? WGProteanPuddle.Slime);
        UpdateProteanPreview();
        UpdateBondedSuit();
    }

    private void UpdateProteanPreview()
    {
        _proteanLook.SetPreview(Profile?.Species == WGProteanSystem.Species ? Profile : null);
    }
}
