using Content.Client._WG.UserInterface.WindowPopout;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Wheel;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Client.Power.Components;
using Robust.Client.Input;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Client._WG.Psionics.Wheel;

public sealed partial class WGPsionicWheelSystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private SharedPopupSystem _popups = default!;

    private static readonly BoundKeyFunction[] Keys =
    {
        WGPsionicWheelKeys.WGEsperOne, WGPsionicWheelKeys.WGEsperTwo,
        WGPsionicWheelKeys.WGEsperThree, WGPsionicWheelKeys.WGEsperFour,
    };

    private readonly string[] _shortcuts = new string[Keys.Length];
    private readonly HashSet<string> _hidden = new();
    private WGEsperWindow? _panel;
    private EntityUid? _owner;
    private EntityUid? _cursorTarget;
    private WGCursorKind _context;

    private void InitializeEsper()
    {
        SubscribeNetworkEvent<WGOpenEsperEvent>(OnPanel);
        var saved = _cfg.GetCVar(WGPsionicsCVars.Shortcuts).Split(',');
        Array.Fill(_shortcuts, string.Empty);
        Array.Copy(saved, _shortcuts, Math.Min(saved.Length, Keys.Length));
        foreach (var id in _cfg.GetCVar(WGPsionicsCVars.HiddenPowers).Split(','))
        {
            if (id.Length > 0)
                _hidden.Add(id);
        }

        var builder = CommandBinds.Builder
            .Bind(WGPsionicWheelKeys.WGOpenPsionicWheel,
                new PointerInputCmdHandler(OnWheelKey, ignoreUp: false, outsidePrediction: true));
        for (var i = 0; i < Keys.Length; i++)
        {
            var slot = i;
            builder.Bind(Keys[i], new PointerInputCmdHandler((in PointerInputCmdHandler.PointerInputCmdArgs args) =>
            {
                if (args.State != BoundKeyState.Down || IsOpen || !Awake())
                    return false;

                return _mind.Reflex(slot) || Activate(_shortcuts[slot], args.EntityUid);
            }, outsidePrediction: true));
        }

        builder.Register<WGPsionicWheelSystem>();
    }

    private bool OnWheelKey(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!Awake())
            return false;
        if (args.State == BoundKeyState.Down)
            KeyDown(args.EntityUid);
        else
            KeyUp();
        return true;
    }

    /// <summary>Each button toggles its own, so the window can stay up beside shut eyes.</summary>
    private void OnPanel(WGOpenEsperEvent ev)
    {
        if (!Awake())
            return;

        Close();
        if (ev.Eyes)
            ToggleEyes();
        else
            ToggleWindow();
    }

    /// <summary>Whether the Esper window is up, popped out or not.</summary>
    public bool WindowOpen => _panel is { IsOpen: true };

    internal bool EyesShut => _mind.Inside;

    /// <summary>Shuts the eyes or opens them, and says so if they won't shut.</summary>
    internal void ToggleEyes()
    {
        if (!_mind.Toggle())
            Refuse(Carried ? "wg-psionics-refuse-carried" : "wg-mind-wont-shut");
    }

    private void Refuse(string why)
    {
        if (_player.LocalEntity is { } local)
            _popups.PopupEntity(Loc.GetString(why), local, local);
    }

    internal void ToggleWindow()
    {
        if (WindowOpen)
            _panel!.Close();
        else
            OpenWindow();
    }

    /// <summary>Uses a power picked in the window. With shut eyes it is reached for from in there, which opens them.</summary>
    internal void Use(string id)
    {
        if (_mind.Inside)
            _mind.Use(id);
        else
            Activate(id);
    }

    /// <summary>Closes the window for as long as an awakening needs the screen, unless it is popped out. True if it was in the way.</summary>
    internal bool PutWindowAway()
    {
        if (!WindowOpen || _ui.GetUIController<WindowPopoutUIController>().IsPoppedOut(_panel!))
            return false;

        _panel!.Close();
        return true;
    }

    /// <summary>Opens a window that was put away again, where it was.</summary>
    internal void BringWindowBack()
    {
        if (Awake() && _panel is { IsOpen: false } panel)
            panel.Open();
    }

    /// <summary>Opens the window: the field plot, the powers, growth and settings.</summary>
    private void OpenWindow()
    {
        _owner = _player.LocalEntity;
        _panel ??= new WGEsperWindow(this);
        _panel.ShowCurrent();
        _panel.OpenCenteredAt(new System.Numerics.Vector2(0.81f, 0.5f));
    }

    internal string Shortcut(int slot) => _shortcuts[slot];
    /// <summary>The key a shortcut is on, or null while it has none.</summary>
    internal string? Binding(int slot) =>
        _input.TryGetKeyBinding(Keys[slot], out _) ? _input.GetKeyFunctionButtonString(Keys[slot]) : null;
    internal bool ShowOnWheel(string id) => !_hidden.Contains(id);

    internal void Assign(int slot, string id)
    {
        if (id.Length > 0)
        {
            var previous = Array.IndexOf(_shortcuts, id);
            if (previous >= 0)
                _shortcuts[previous] = _shortcuts[slot];
        }

        _shortcuts[slot] = id;
        _cfg.SetCVar(WGPsionicsCVars.Shortcuts, string.Join(",", _shortcuts));
        _cfg.SaveToFile();
    }

    internal void ToggleWheelPower(string id)
    {
        if (!_hidden.Remove(id))
            _hidden.Add(id);
        _cfg.SetCVar(WGPsionicsCVars.HiddenPowers, string.Join(",", _hidden));
        _cfg.SaveToFile();
    }

    private WGCursorKind Classify(EntityUid? candidate)
    {
        if (candidate is not { Valid: true } uid || !TryComp(uid, out TransformComponent? xform))
            return WGCursorKind.Empty;
        if (HasComp<MobStateComponent>(uid))
            return WGCursorKind.Person;
        if (HasComp<ApcPowerReceiverComponent>(uid))
            return WGCursorKind.Machine;
        if (xform.Anchored)
            return WGCursorKind.Structure;
        return TryComp<PhysicsComponent>(uid, out var body) && body.BodyType == BodyType.Dynamic
            ? WGCursorKind.Loose : WGCursorKind.Empty;
    }

    /// <summary>Resolve the currently granted action each time. A saved shortcut never grants a power.</summary>
    internal bool Activate(string id, EntityUid? original = null)
    {
        if (id.Length == 0 || !Awake() || LocalPsion() is not { } psion)
            return false;

        // Said before they choose a target. The server says it to anything that gets past here.
        if (Carried)
        {
            Refuse("wg-psionics-refuse-carried");
            return false;
        }

        foreach (var granted in psion.Powers)
        {
            if (granted.Id != id || !_proto.TryIndex(granted, out var power)
                || power.Page == WGPsionicPage.Undercurrent && psion.UndercurrentBarred)
                continue;

            foreach (var (action, _) in _actions.GetClientActions())
            {
                if (MetaData(action).EntityPrototype?.ID != power.Action.Id)
                    continue;

                EntityUid? item = null;
                if (_cfg.GetCVar(WGPsionicsCVars.QuickItems) && original is { Valid: true } target
                    && WGPerception.QuickItem(power, Classify(target), psion.OverdrawArmed, psion.Holds)
                    && HasComp<ItemComponent>(target) && _player.LocalEntity is { } owner
                    && !HasComp<WGPsionicGripperComponent>(owner))
                    item = target;

                // Whoever they are lifting is who a Slam is for. There is nothing to aim.
                if (id == WGPsionics.Slam)
                    item = Lifting();

                _ui.GetUIController<ActionUIController>().WGPsionicsUse(action, item);
                return true;
            }
        }

        return false;
    }
}
