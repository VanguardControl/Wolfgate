using Content.Client._WG.Psionics.Mind;
using Content.Client.Actions;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Carried;
using Content.Shared._WG.Psionics.Heat;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>
/// Opens the psionic wheel on its key, works out what it shows from the psion's own component, and performs a chosen
/// power through the same action the hotbar uses.
/// </summary>
public sealed partial class WGPsionicWheelSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGPsionicMindSystem _mind = default!;
    [Dependency] private WGPsionicCarriedSystem _carried = default!;

    /// <summary>A press held at least this long chooses the cell it is let go over; a shorter one leaves the wheel open.</summary>
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(0.25);

    private readonly List<WGPsionicWheelPower> _powers = new();
    private readonly Dictionary<string, (EntityUid Id, BaseActionComponent Comp)> _byPrototype = new();
    private WGPsionicWheelPopup? _popup;
    private TimeSpan _pressedAt;
    private bool _holding;

    /// <summary>The page the psion last chose; kept while the wheel is closed.</summary>
    public WGPsionicWheelPage Page { get; set; } = WGPsionicWheelPage.Powers;

    public bool IsOpen => _popup is { Visible: true };

    public override void Initialize()
    {
        base.Initialize();
        InitializeEsper();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGPsionicWheelSystem>();
        Close();
        _panel?.Close();
        _panel = null;
        _popup?.Orphan();
        _popup = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
#if DEBUG
        if (_cfg.GetCVar(WGPsionicsCVars.FieldCapture) || _cfg.GetCVar(WGFieldDemoVars.FieldOpen) ||
            _cfg.GetCVar(WGFieldDemoVars.ReviewHandler))
            CaptureField(frameTime);
#endif
        if (_owner != _player.LocalEntity || !Awake())
        {
            if (IsOpen)
                Close();
            if (_panel != null)
            {
                _panel.Close();
                _panel = null;
            }
            _owner = _player.LocalEntity;
        }
    }

    private void KeyDown(EntityUid? target)
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        if (!Awake())
            return;

        _mind.Open();
        _owner = _player.LocalEntity;
        _cursorTarget = target;
        _context = _cfg.GetCVar(WGPsionicsCVars.ContextWheel) ? Classify(target) : WGCursorKind.Empty;
        _popup ??= new WGPsionicWheelPopup(this);
        _pressedAt = _timing.RealTime;
        _holding = true;
        _popup.OpenOnCursor();
    }

    private void KeyUp()
    {
        if (!_holding)
            return;

        _holding = false;
        if (!IsOpen || _timing.RealTime - _pressedAt < HoldTime)
            return;

        // Let go where it opened, without the pointer having moved to a cell: that is a tap held too long, not a choice.
        if (_popup?.HoveredCell is { Power: not null } cell && _popup.Wandered)
            Choose(cell);
        else
            Close();
    }

    public void Close()
    {
        _holding = false;
        _cursorTarget = null;
        _context = WGCursorKind.Empty;
        if (_popup is { Visible: true })
            _popup.Close();
    }

    /// <summary>Use the target captured before the wheel moved over it.</summary>
    public void Choose(WGPsionicWheelCell cell)
    {
        var target = _cursorTarget;
        Close();
        if (_owner == _player.LocalEntity && cell.Power != null)
            Activate(cell.Power.ID, target);
    }

    /// <summary>Sends the psion's new colour to the server.</summary>
    public void SetColour(Color colour)
    {
        RaiseNetworkEvent(new WGPsionicSetColourEvent(colour.WithAlpha(1f)));
    }

    /// <summary>Whether the local player is a psion who is awake: no power answers one who is out cold or dead.</summary>
    internal bool Awake()
    {
        return _cfg.GetCVar(WGPsionicsCVars.Enabled) && _player.LocalEntity is { } local && HasComp<WGPsionComponent>(local) && _blocker.CanConsciouslyPerformAction(local);
    }

    /// <summary>Whether somebody carries the local player, so that nothing would answer them.</summary>
    internal bool Carried => _player.LocalEntity is { } local && _carried.IsCarried(local);

    /// <summary>Whoever the local player is holding up with Lift.</summary>
    private EntityUid? Lifting()
    {
        var lifted = EntityQueryEnumerator<WGPsionicLiftedComponent>();
        while (lifted.MoveNext(out var uid, out var lift))
        {
            if (lift.Psion is { } psion && psion == _player.LocalEntity)
                return uid;
        }

        return null;
    }

    /// <summary>The local player's psion component, if they are one.</summary>
    public WGPsionComponent? LocalPsion()
    {
        return _player.LocalEntity is { } local && TryComp<WGPsionComponent>(local, out var psion) ? psion : null;
    }

    /// <summary>Works out everything the wheel shows from the local psion as they are now.</summary>
    public void Refresh(WGPsionicWheelView view)
    {
        view.Cells.Clear();
        view.Psion = LocalPsion();
        view.Now = _timing.CurTime;
        view.Enabled = _cfg.GetCVar(WGPsionicsCVars.Enabled);
        view.ReducedMotion = _cfg.GetCVar(CCVars.ReducedMotion);
        view.Carried = Carried;
        view.HasHeat = HasComp<WGPsionicCarriedHeatComponent>(_player.LocalEntity);
        view.SlamPrice = Lifting() != null && _proto.TryIndex<WGPsionicPowerPrototype>(WGPsionics.Slam, out var slam)
            ? WGPsionics.SlamPrice(slam, _proto)
            : null;
        view.Hidden = 0;
        if (view.Psion is not { } psion)
            return;

        _powers.Clear();
        foreach (var id in psion.Powers)
        {
            if (_proto.TryIndex(id, out var power))
                _powers.Add(Describe(power));
        }

        view.HasUndercurrent = !psion.UndercurrentBarred && WGPsionicWheelLayout.HasUndercurrent(_powers);
        view.Page = view.HasUndercurrent ? Page : WGPsionicWheelPage.Powers;
        var layout = WGPsionicWheelLayout.Build(_powers, view.Page, psion.Primary, psion.Secondary);
        if (layout.Hidden.Count > 0 && _powers.RemoveAll(power => _hidden.Contains(power.Id)) > 0)
        {
            // Powers the player took off the wheel give up their cells to those that found none.
            layout = WGPsionicWheelLayout.Build(_powers, view.Page, psion.Primary, psion.Secondary);
        }

        view.Hidden = layout.Hidden.Count;

        _byPrototype.Clear();
        foreach (var (id, comp) in _actions.GetClientActions())
        {
            if (MetaData(id).EntityPrototype?.ID is { } protoId)
                _byPrototype.TryAdd(protoId, (id, comp));
        }

        var powersPage = view.Page == WGPsionicWheelPage.Powers;
        if (layout.Centre != null || powersPage)
            AddCell(view, WGPsionicWheelRing.Centre, 0, layout.Centre);

        for (var i = 0; i < WGPsionicWheelLayout.InnerCells; i++)
        {
            if (layout.Inner[i] != null || powersPage)
                AddCell(view, WGPsionicWheelRing.Inner, i, layout.Inner[i]);
        }

        for (var i = 0; i < WGPsionicWheelLayout.OuterCells; i++)
        {
            if (layout.Outer[i] != null)
                AddCell(view, WGPsionicWheelRing.Outer, i, layout.Outer[i]);
        }
    }

    /// <summary>What the layout needs to know about a power.</summary>
    public static WGPsionicWheelPower Describe(WGPsionicPowerPrototype power)
    {
        return new WGPsionicWheelPower(power.ID, power.Page, power.Discipline?.Id, power.Parent?.Id, power.Depth);
    }

    private void AddCell(WGPsionicWheelView view, WGPsionicWheelRing ring, int index, string? power)
    {
        var cell = new WGPsionicWheelCell
        {
            Ring = ring,
            Index = index,
            Axial = WGPsionicWheelLayout.Axial(ring, index),
        };

        if (power != null && _proto.TryIndex<WGPsionicPowerPrototype>(power, out var proto))
        {
            // Filter after layout so a learned gesture always points to the same slot.
            if (_hidden.Contains(proto.ID))
                return;
            var hinted = proto.ContextFreeRank <= 0 || (view.Psion?.Rank ?? 0) < proto.ContextFreeRank;
            if (hinted && !WGPerception.Matches(proto.Context, _context))
                return;
            if (hinted && _context != WGCursorKind.Empty && proto.ContextPrototype is { } required
                && (_cursorTarget is not { } uid || !TryComp(uid, out MetaDataComponent? metadata)
                    || metadata.EntityPrototype?.ID != required.Id))
                return;
            cell.Power = proto;
            if (_byPrototype.TryGetValue(proto.Action.Id, out var action))
            {
                cell.Action = action.Id;
                cell.ActionComp = action.Comp;
                if (action.Comp.IconOn != null)
                    cell.IconOn = _sprite.Frame0(action.Comp.IconOn);
            }

            if (proto.Icon != null)
                cell.Icon = _sprite.Frame0(proto.Icon);
            else if (cell.ActionComp?.Icon is { } icon)
                cell.Icon = _sprite.Frame0(icon);
        }

        view.Cells.Add(cell);
    }
}
