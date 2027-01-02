#if DEBUG
using System.IO;
using System.Linq;
using Content.Client._WG.Psionics.Lab;
using Content.Client._WG.Psionics.Undertow;
using Content.Client._WG.LoreBook;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Robust.Shared.Configuration;
using Robust.Client.Graphics;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;

namespace Content.Client._WG.Psionics.Wheel;

[CVarDefs]
public sealed class WGFieldDemoVars
{
    public static readonly CVarDef<bool> ReviewHandler =
        CVarDef.Create("wg.psionics.handler_capture", false, CVar.CLIENTONLY);
    public static readonly CVarDef<bool> FieldOpen =
        CVarDef.Create("wg.psionics.field_open", false, CVar.CLIENTONLY);
}

public sealed partial class WGPsionicWheelSystem
{
    [Dependency] private IClyde _captureClyde = default!;
    [Dependency] private IResourceManager _files = default!;
    private float _frameSeconds;
    private int _step;
    private float _waiting;
    private float _stormAge;
    private bool _stormCaptured;
    private bool _restorePanel;

    /// <summary>Capture the actual rendered game window to this preview's private user data.</summary>
    private void CaptureField(float dt)
    {
        if (!_stormCaptured && _cfg.GetCVar(WGPsionicsCVars.FieldCapture) && LocalPsion() is { Strain: > 0 })
        {
            if (_stormAge == 0f)
            {
                _restorePanel = _panel is { IsOpen: true };
                _panel?.Close();
            }

            _stormAge += dt;
            if (_stormAge < 2.55f)
                return;
            CaptureFrame(14);
            _stormCaptured = true;
            return;
        }

        if (_restorePanel)
        {
            _restorePanel = false;
            OpenWindow();
        }

        if (_step >= 13)
            return;
        if (_cfg.GetCVar(WGFieldDemoVars.ReviewHandler))
        {
            if (_player.LocalEntity == null)
                return;
            _frameSeconds += dt;
            if (_frameSeconds < 6)
                return;
            _ui.GetUIController<WGLoreBookUIController>().Window?.Close();
            if (_step == 0 && _frameSeconds >= 8)
            {
                _step = 1;
                CaptureFrame(0);
            }
            else if (_step >= 1 && _frameSeconds >= 18 && _ui.WindowRoot.Children
                         .OfType<WGEsperLabControlWindow>().FirstOrDefault() is { } console)
            {
                // Alternate the real page switch and the rendered frame, leaving layout time in between.
                if (_step % 2 == 0)
                    console.PreviewPage(_step / 2);
                else
                    CaptureFrame(_step + 1);
                _step = _step == 7 ? 13 : _step + 1;
                _frameSeconds = 17;
            }
            return;
        }
        if (!Awake())
            return;
        var look = EntityManager.System<WGPsionicLookSystem>();
        if (look.Sample == null || look.Sample.Contacts.Count == 0)
        {
            _waiting += dt;
            if (!look.Looking && _waiting > 3f)
            {
                _waiting = 0;
                Activate("WGPsionicLook");
            }
            return;
        }

        _frameSeconds += dt;
        if (_frameSeconds < (_step == 0 ? 5f : _step == 3 ? 0.6f : 2.2f))
            return;
        _frameSeconds = 0;
        var frame = _step++;
        switch (frame)
        {
            case 0:
                _ui.GetUIController<WGLoreBookUIController>().Window?.Close();
                if (_panel is not { IsOpen: true })
                    OpenWindow();
                if (!_cfg.GetCVar(WGPsionicsCVars.FieldCapture))
                    _step = 13;
                return;
            case 2:
                look.Pulse();
                return;
            case 4:
                look.Band = WGFieldBand.Heat;
                return;
            case 6:
                look.Band = WGFieldBand.All;
                look.Trace = null;
                _panel?.Close();
                return;
            case 8:
                OpenWindow();
                look.Pulse();
                return;
            case 10:
                _panel?.PreviewNorth();
                return;
            case 12:
                return;
        }
        Log.Info($"Field capture {frame} at {_captureClyde.ScreenSize} contacts={look.Sample.Contacts.Count}.");
        CaptureFrame(frame);
    }

    private void CaptureFrame(int frame)
    {
        _captureClyde.Screenshot(ScreenshotType.Final, image =>
        {
            using var shot = image;
            using var file = _files.UserData.Open(new ResPath($"/Field-{frame}.png"), FileMode.Create, FileAccess.Write, FileShare.None);
            shot.SaveAsPng(file);
            Log.Info($"ASF frame {frame} saved.");
        });
    }
}
#endif
