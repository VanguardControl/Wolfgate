using Content.Client._WG.Humanoid;

namespace Content.Client._WG.Genitals.UI;

/// <summary>Under the adult description: when it shows, and the one the character has as a cyborg.</summary>
public sealed partial class WolfgateGenitalEditor
{
    private WolfgateDescriptionWindow? _borgNsfwWindow;

    private void InitializeNsfwOptions()
    {
        NsfwUndressedCheck.OnToggled += args => SetNsfwUndressedOnly(args.Pressed);
        BorgNsfwButton.OnPressed += _ => OpenBorgNsfwWindow();
    }

    /// <summary>Syncs both controls with the anatomy profile.</summary>
    private void UpdateNsfwOptions()
    {
        NsfwUndressedCheck.Pressed = _profile.NsfwUndressedOnly;
        BorgNsfwButton.Text = Loc.GetString(_profile.BorgNsfwText.Length == 0
            ? "wg-genitals-borg-nsfw-add"
            : "wg-genitals-borg-nsfw-edit");
    }

    private void SetNsfwUndressedOnly(bool undressedOnly)
    {
        if (undressedOnly == _profile.NsfwUndressedOnly)
            return;

        _profile = _profile.WithNsfwUndressedOnly(undressedOnly);
        OnProfileChanged?.Invoke(_profile);
    }

    private void OpenBorgNsfwWindow()
    {
        CloseBorgNsfwWindow();

        _borgNsfwWindow = new WolfgateDescriptionWindow(
            _profile.BorgNsfwText,
            Loc.GetString("wg-genitals-borg-nsfw-placeholder"),
            Loc.GetString("wg-genitals-borg-nsfw-title"));
        _borgNsfwWindow.OnTextChanged += text => SetBorgNsfwText(text.Trim());
        _borgNsfwWindow.OnClose += () => _borgNsfwWindow = null;
        _borgNsfwWindow.OpenCentered();
    }

    private void SetBorgNsfwText(string text)
    {
        if (text == _profile.BorgNsfwText)
            return;

        _profile = _profile.WithBorgNsfwText(text);
        UpdateNsfwOptions();
        OnProfileChanged?.Invoke(_profile);
    }

    private void CloseBorgNsfwWindow()
    {
        _borgNsfwWindow?.Close();
        _borgNsfwWindow = null;
    }
}
