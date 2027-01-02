#if DEBUG
using System.IO;
using Content.Client._Crescent.SpaceBiomes;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Screens;
using Content.Shared._WG.Srom;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;

namespace Content.Client._WG.Srom;

/// <summary>Opt-in screenshot of the actual running client in the local rehearsal.</summary>
public sealed partial class WGSromCapture : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceManager _files = default!;
    private float _age;
    private bool _done;
    private bool _restoreChat;

    public override void FrameUpdate(float frameTime)
    {
        if (_done && _restoreChat && _ui.ActiveScreen is InGameScreen previous)
        {
            previous.ChatBox.Visible = true;
            _restoreChat = false;
        }
        if (_done || !_cfg.GetCVar(WGSromCVars.Capture) ||
            !HasComp<WGSromAvatarComponent>(_players.LocalEntity))
            return;
        _ui.GetUIController<WGLoreBookUIController>().Window?.Close();
        _age += frameTime;
        if (_ui.ActiveScreen is InGameScreen screen && screen.ChatBox.Visible)
        {
            screen.ChatBox.Visible = false;
            _restoreChat = true;
        }
        // Let the arrival banner fade before taking the garden portrait.
        if (_age < 5 || (_age < 45 && _overlays.TryGetOverlay<SpaceBiomeTextOverlay>(out var banner)
                         && !string.IsNullOrEmpty(banner.Text)))
            return;
        _done = true;
        _clyde.Screenshot(ScreenshotType.Final, image =>
        {
            using var shot = image;
            using var file = _files.UserData.Open(new ResPath("/Srom.png"), FileMode.Create, FileAccess.Write, FileShare.None);
            shot.SaveAsPng(file);
            Log.Info("Srom frame saved.");
        });
    }
}
#endif
