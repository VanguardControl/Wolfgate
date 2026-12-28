using System.Numerics;
using Content.Client._WG.Psionics.Awakening;
using Content.Client._WG.Psionics.Echo;
using Content.Client._WG.Psionics.Progression;
using Content.Client._WG.Psionics.Undertow;
using Content.Client._WG.Psionics.Wheel;
using Content.Client.Actions;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Stealth.Components;
using Content.Shared.Stunnable;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>
/// The Esper turned inwards: they shut their eyes. It turns Sense on while they are shut, fades the ordinary interface out,
/// and lets go the moment something hurts. The Esper window has a button of its own and can stay open over it.
/// </summary>
public sealed partial class WGPsionicMindSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicEchoSystem _echo = default!;
    [Dependency] private WGPsionicLookSystem _look = default!;
    [Dependency] private WGPsionicLanternSystem _lanterns = default!;
    [Dependency] private WGPsionicShrineViewSystem _shrines = default!;
    [Dependency] private WGPsionicWheelSystem _wheel = default!;
    [Dependency] private WGAwakeningSystem _awakening = default!;

    internal const string Look = "WGPsionicLook";

    /// <summary>The colours an Esper can choose with their eyes shut. The window has sliders for any other.</summary>
    internal static readonly (string Key, Color Colour)[] Hues =
    {
        ("violet", Color.FromHex("#c79bff")),
        ("rose", Color.FromHex("#ff8fb4")),
        ("ember", Color.FromHex("#ff9a5c")),
        ("gold", Color.FromHex("#ffd479")),
        ("moss", Color.FromHex("#9be08a")),
        ("tide", Color.FromHex("#6fe0d2")),
        ("blue", WGPsionics.FleetBlue),
        ("ash", Color.FromHex("#dfe4ee")),
    };

    private static readonly ResPath Signs = new("/Textures/_WG/Psionics/Mind/signs.rsi");

    // What throws the eyes open, by its line in mind.ftl. The plain words are under "-plain".
    private const string Hurt = "wg-mind-hurt";
    private const string PickedUp = "wg-mind-carried";

    /// <summary>Damage at once that throws an Esper back into the room. Bleeding and the like come in smaller sips.</summary>
    private const float Startling = 3f;

    /// <summary>How long a reach takes to leave the body before the eyes open on it.</summary>
    private const float ReachSeconds = 0.5f;

    private const float SettleSeconds = 0.6f;
    private const float PersonRange = 12f;

    /// <summary>From where a shrine floats to the middle of what is drawn of it, in game pixels.</summary>
    private static readonly Vector2 ShrineRise = new(0f, -24f);

    private readonly WGMindCurtain _curtain = new();
    private readonly WGPsionicWheelView _view = new();
    private readonly Dictionary<string, (EntityUid Id, BaseActionComponent Comp)> _actionsByPrototype = new();
    private Dictionary<EntityUid, float> _ringing = new(WGPerception.ContactLimit);
    private Dictionary<EntityUid, float> _lastRinging = new(WGPerception.ContactLimit);
    private readonly System.Random _random = new();
    private WGPsionicMindOverlay _overlay = default!;
    private WGPsionicMindView? _words;
    private EntityUid? _owner;
    private UIScreen? _screen;
    private Matrix3x2 _toMind = Matrix3x2.Identity;
    private Vector2 _size;
    private Vector2 _middle;
    private Vector2 _half;
    private bool _ownLook;
    private float _lookRetry;
    private float _refresh;
    private int _held;
    private float _harm;
    private WGMindGlyph? _reaching;
    private float _reachIn;
    private float _catIn = 7f;
    private float _loud;

    internal readonly WGMindState State = new();
    internal readonly List<WGMindGlyph> Glyphs = new();
    internal readonly List<WGMindSpot> Spots = new();
    internal readonly List<WGMindFlight> Flights = new();
    internal readonly List<(EntityUid Uid, SpriteComponent Sprite, float Beat)> People = new();
    internal WGMindSpot? Hot { get; private set; }

    /// <summary>The lantern they are pointing at, which waits while they read what it says.</summary>
    internal int? Lantern => Hot is { Kind: WGMindSpotKind.Lantern } over ? over.Index : null;
    internal string? Selected { get; private set; }
    internal WGMindListen Listen { get; private set; }
    internal Vector2 Lean { get; private set; }
    internal Vector2? Cat { get; private set; }
    internal UIBox2 Words { get; private set; }

    /// <summary>What the chat covers, which no power should sit under.</summary>
    internal UIBox2 Chat { get; private set; }

    /// <summary>The colour drawn for what is the Esper's own.</summary>
    internal Color Tint => LocalPsion is { } psion
        ? psion.BurnoutRemaining > 0f || psion.Chrome ? Color.InterpolateBetween(psion.Colour, Color.FromHex("#8a8f9b"), 0.75f) : psion.Colour
        : WGPsionics.FleetBlue;

    internal WGPsionComponent? LocalPsion => _wheel.LocalPsion();

    /// <summary>How much the picture sways with noise.</summary>
    internal float Loud => _loud;

    internal bool Crumbling => LocalPsion is { Interference: >= WGEsperInterferenceLevel.Suppress };

    /// <summary>Whether the eyes are shut, or on their way there.</summary>
    public bool Inside => !State.Awake;

    /// <summary>Whether shut eyes show something other than the room, here or in the Awakening.</summary>
    public bool Away => State.Shut || _awakening.Scene is { Inside: true };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionComponent, DamageChangedEvent>(OnDamage);
        Subs.CVar(_cfg, CCVars.ReducedMotion, calm => State.Calm = calm, true);
        _overlay = new WGPsionicMindOverlay(this);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        LetGo();
        _overlays.RemoveOverlay(_overlay);
    }

    /// <summary>Shuts the eyes, or opens them. False when this is no moment for it, such as a view that isn't the body's own.</summary>
    public bool Toggle()
    {
        if (Inside)
        {
            Open();
            return true;
        }

        return Close();
    }

    /// <summary>Shuts the eyes and ends up at a place.</summary>
    public bool Close(WGMindPlace place = WGMindPlace.Room)
    {
        if (Inside || _awakening.Scene != null || LocalPsion == null || _ui.ActiveScreen is not InGameScreen screen || screen.GetWidget<MainViewport>() == null
            || _player.LocalEntity is not { } local || !TryComp(local, out EyeComponent? eye) || _eye.CurrentEye != eye.Eye
            || HasComp<StunnedComponent>(local) || _wheel.Carried)
            return false;

        LetGo();
        _owner = local;
        _screen = screen;
        _words = new WGPsionicMindView(this, screen);
        screen.AddChild(_words);
        _curtain.Gather(screen, _words);
        _curtain.GatherGauges(_ui.PopupRoot);
        _overlays.AddOverlay(_overlay);
        _held = LocalPsion.Holds;
        _harm = CompOrNull<DamageableComponent>(local)?.TotalDamage.Float() ?? 0f;
        _refresh = 0f;
        _catIn = 6f + _random.NextSingle() * 6f;
        _ownLook = !_look.Looking;
        _lookRetry = 0f;
        State.Close(place);
        return true;
    }

    /// <summary>Opens the eyes. Startled by something, they fly open and say what it was.</summary>
    public void Open(string? startledBy = null)
    {
        if (!Inside)
            return;

        Selected = null;
        Hot = null;
        Cat = null;
        _reaching = null;
        Flights.Clear();
        State.Open(startledBy != null, startledBy == Hurt);
        if (startledBy != null)
            Say(Loc.GetString(startledBy), Loc.GetString($"{startledBy}-plain"));
        else
            Say(string.Empty, string.Empty, 0f);
    }

    /// <summary>Opens shut eyes for the Escape key. False if they were open.</summary>
    public bool OpenOnEscape()
    {
        if (_awakening.OpenOnEscape())
            return true;

        if (!Inside)
            return false;

        Open();
        return true;
    }

    /// <summary>Has the eyes open at once, for another scene to close them.</summary>
    public void Wake() => LetGo();

    /// <summary>Everything back as it was, at once.</summary>
    private void LetGo()
    {
        State.Open();
        while (State.Moving)
        {
            State.Step(1f, 0f);
        }

        _curtain.Restore();
        _words?.Orphan();
        _words = null;
        _screen = null;
        _overlays.RemoveOverlay(_overlay);
        _look.Covered = false;
        Selected = null;
        Hot = null;
        Cat = null;
        _reaching = null;
        Flights.Clear();
        Spots.Clear();
        People.Clear();
        _ringing.Clear();
        _lastRinging.Clear();
    }

    private void OnDamage(Entity<WGPsionComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Owner != _owner)
            return;

        // The change a client is given counts backwards, so it is worked out from the total.
        var harm = args.Damageable.TotalDamage.Float();
        if (harm - _harm >= Startling)
            Open(Hurt);
        _harm = harm;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_words == null)
        {
            SettleLook(frameTime);
            return;
        }

        if (_owner is not { } owner || owner != _player.LocalEntity || _ui.ActiveScreen != _screen || LocalPsion is not { } psion
            || !_cfg.GetCVar(WGPsionicsCVars.Enabled) || !_wheel.Awake() || !TryComp(owner, out EyeComponent? eye) || _eye.CurrentEye != eye.Eye)
        {
            LetGo();
            return;
        }

        if (Inside && HasComp<StunnedComponent>(owner))
            Open(Hurt);
        else if (Inside && _wheel.Carried)
            Open(PickedUp);

        frameTime = Math.Min(frameTime, 0.1f);
        var wasShut = State.Shut;
        if (State.Step(frameTime, psion.OverdrawArmed ? 1f : psion.Strain * 0.2f) && _look.Looking)
            _look.Pulse();
        if (State.Shut && !wasShut)
            Say(string.Empty, string.Empty, 0f);

        _look.Covered = State.Shut;
        _curtain.Set(State.Hud);
        SettleLook(frameTime);
        UpdateSaying(frameTime);
        if (State.Awake && !State.Moving)
        {
            _curtain.Restore();
            _overlays.RemoveOverlay(_overlay);
            if (!Speaking)
                LetGo();
            return;
        }

        var loud = psion.Quiet switch
        {
            WGPsionicQuiet.Loud or WGPsionicQuiet.Dampened => 1f,
            WGPsionicQuiet.Murmur => 0.34f,
            _ => 0f,
        };
        _loud += (loud - _loud) * Math.Min(1f, frameTime * 3f);
        if (!State.Shut)
            return;

        // Legs know the way up.
        if (State.Place != WGMindPlace.Room && TryComp(owner, out InputMoverComponent? mover)
            && (mover.HeldMoveButtons & (MoveButtons.Up | MoveButtons.Down | MoveButtons.Left | MoveButtons.Right)) != 0)
            Go(WGMindPlace.Room);

        _refresh -= frameTime;
        if (_refresh <= 0f)
        {
            _refresh = 0.2f;
            FollowBand();
            RefreshGlyphs(psion);
        }

        RefreshPeople(owner);
        RefreshSpots(psion, owner);
        RefreshPointer(frameTime);
        RefreshFlights(psion, frameTime);
        RefreshCat(frameTime);
    }

    /// <summary>The overlay says what space it has to draw in.</summary>
    internal void Framed(Vector2 size, Vector2 middle, Vector2 half, Matrix3x2 toMind)
    {
        _size = size;
        _middle = middle;
        _half = half;
        _toMind = toMind;
    }

    // Moving about.

    internal void Go(WGMindPlace place)
    {
        if (!State.Shut || State.Place == place)
            return;

        Selected = null;
        Hot = null;
        Hush();
        State.Go(place);
    }

    /// <summary>One step towards waking.</summary>
    internal void Up()
    {
        switch (State.Place)
        {
            case WGMindPlace.Room:
                Open();
                break;
            case WGMindPlace.Self:
                Go(WGMindPlace.Room);
                break;
            default:
                Go(WGMindPlace.Self);
                break;
        }
    }

    /// <summary>One step further in.</summary>
    internal void Down()
    {
        if (State.Place == WGMindPlace.Room)
            Go(WGMindPlace.Self);
        else if (State.Place == WGMindPlace.Self)
            Go(WGMindPlace.Under);
    }

    internal void Attend(WGMindListen listen)
    {
        Listen = listen;
        _look.Band = Band(listen);
        Hush();
        Beat();
    }

    private static WGFieldBand Band(WGMindListen listen) => listen switch
    {
        WGMindListen.Power => WGFieldBand.Power,
        WGMindListen.Warmth => WGFieldBand.Heat,
        WGMindListen.Iron => WGFieldBand.Magnetic,
        WGMindListen.Cracks => WGFieldBand.Damage | WGFieldBand.Critical,
        WGMindListen.Movement => WGFieldBand.Vibration,
        _ => WGFieldBand.All,
    };

    /// <summary>The window's filters choose the same band, so what is listened for here follows them.</summary>
    private void FollowBand()
    {
        if (Band(Listen) == _look.Band)
            return;

        Listen = WGMindListen.Everything;
        foreach (var listen in Enum.GetValues<WGMindListen>())
        {
            if (Band(listen) != _look.Band)
                continue;

            Listen = listen;
            return;
        }
    }

    private void Beat()
    {
        State.Beat();
        _look.Pulse();
    }

    internal bool Hears(WGMindListen what) => Listen == WGMindListen.Everything || Listen == what;

    // The pointer.

    internal void Press()
    {
        if (!State.Shut || _reaching != null)
            return;

        switch (Hot)
        {
            case { Kind: WGMindSpotKind.Body }:
                Go(State.Place == WGMindPlace.Self ? WGMindPlace.Habits : WGMindPlace.Self);
                break;
            case { Kind: WGMindSpotKind.Power, Glyph.Power: { } power }:
                Selected = Selected == power.ID ? null : power.ID;
                break;
            case { Kind: WGMindSpotKind.Contact } contact:
                var target = GetNetEntity(contact.Entity);
                _look.Trace = _look.Trace == target ? null : target;
                Beat();
                break;
            case { Kind: WGMindSpotKind.Hue } hue:
                _wheel.SetColour(Hues[hue.Index].Colour);
                break;
            case { Kind: WGMindSpotKind.Shrine } shrine when Touches(shrine.Entity):
                RaiseNetworkEvent(new WGPsionicShrineTouchEvent(GetNetEntity(shrine.Entity)));
                break;
            case { Kind: WGMindSpotKind.Cat }:
                Cat = null;
                _catIn = 14f + _random.NextSingle() * 10f;
                Say(Loc.GetString("wg-mind-perhaps"), string.Empty, 3f);
                break;
            default:
                if (Selected != null)
                    Selected = null;
                else if (State.Place == WGMindPlace.Room)
                    Beat();
                break;
        }
    }

    internal bool IsHot(WGMindGlyph glyph)
    {
        return glyph.Power is { } power && (Hot is { Kind: WGMindSpotKind.Power } over ? over.Glyph?.Power?.ID == power.ID : Selected == power.ID);
    }

    /// <summary>The power whose price the Focus shows.</summary>
    internal WGMindGlyph? Leaning
    {
        get
        {
            if (State.Place is not (WGMindPlace.Self or WGMindPlace.Under))
                return null;

            foreach (var glyph in Glyphs)
            {
                if (IsHot(glyph) && glyph.Usable && Price(glyph) > 0 && glyph.Seat.Arch == (State.Place == WGMindPlace.Under))
                    return glyph;
            }

            return null;
        }
    }

    internal int Price(WGMindGlyph glyph)
    {
        if (glyph.Power is not { } power)
            return 0;

        _view.Psion = LocalPsion;
        _view.Pay(power, out var total, out _);
        return total;
    }

    internal WGMindGlyph? Find(string? id)
    {
        foreach (var glyph in Glyphs)
        {
            if (glyph.Power != null && glyph.Power.ID == id)
                return glyph;
        }

        return null;
    }

    // Powers.

    /// <summary>Uses the selected power. What only concerns the Esper is done where they are; anything else opens their eyes on the way out.</summary>
    internal void Reach()
    {
        if (Find(Selected) is not { Power: { } power } glyph || _reaching != null || !glyph.Usable || glyph.Cooling > 0f)
            return;

        if (power.ID == Look)
        {
            Go(WGMindPlace.Room);
            return;
        }

        if (power.ID is WGPsionics.BeStill or WGPsionics.Overdraw)
        {
            _wheel.Activate(power.ID);
            Selected = null;
            _refresh = 0.1f;
            return;
        }

        var total = Price(glyph);
        var held = LocalPsion?.Holds ?? 0;
        for (var i = 0; i < total; i++)
        {
            Flights.Add(new WGMindFlight { From = _middle, To = _overlay.Place(glyph.Seat), Done = -i * 0.16f, Borrowed = i >= held });
        }

        _reaching = glyph;
        _reachIn = State.Calm || total == 0 ? 0.05f : ReachSeconds;
    }

    /// <summary>A reflex key: over a power it is given to that power, anywhere else it does what it does with open eyes.</summary>
    internal bool Reflex(int slot)
    {
        if (!Inside)
            return false;

        if (State.Shut && State.Place is WGMindPlace.Self or WGMindPlace.Under && (Hot?.Glyph?.Power?.ID ?? Selected) is { } id)
        {
            Assign(slot, id);
            return true;
        }

        Use(_wheel.Shortcut(slot));
        return true;
    }

    /// <summary>Uses a power that wasn't pointed at in here: one on a reflex, or picked in the Esper window.</summary>
    internal void Use(string id)
    {
        if (Find(id) is not { Usable: true })
            return;

        Selected = id;
        Reach();
    }

    /// <summary>Puts a power on a reflex, or takes it off the one it was on.</summary>
    internal void Assign(int slot, string id)
    {
        var off = _wheel.Shortcut(slot) == id;
        _wheel.Assign(slot, off ? string.Empty : id);
        _refresh = 0f;
        if (off)
            return;

        Say(Loc.GetString("wg-mind-reflex-set"), _wheel.Binding(slot) is { } key
            ? Loc.GetString("wg-mind-reflex-set-plain", ("index", slot + 1), ("key", key))
            : Loc.GetString("wg-mind-reflex-unbound", ("index", slot + 1)), 4f);
    }

    internal string? Binding(int slot) => _wheel.Binding(slot);

    internal bool OnWheel(string id) => _wheel.ShowOnWheel(id);

    internal void ToggleWheel(string id) => _wheel.ToggleWheelPower(id);

    internal bool Habit(CVarDef<bool> habit) => _cfg.GetCVar(habit);

    internal void Turn(CVarDef<bool> habit)
    {
        _cfg.SetCVar(habit, !_cfg.GetCVar(habit));
        _cfg.SaveToFile();
    }

    internal bool WindowOpen => _wheel.WindowOpen;

    /// <summary>Opens or closes the Esper window over the closed-eye view, which has no hotbar to press its button on.</summary>
    internal void ToggleWindow() => _wheel.ToggleWindow();

    // What there is to show.

    private void RefreshGlyphs(WGPsionComponent psion)
    {
        _view.Psion = psion;
        _view.Now = _timing.CurTime;
        _view.Enabled = _cfg.GetCVar(WGPsionicsCVars.Enabled);
        _actionsByPrototype.Clear();
        foreach (var (id, comp) in _actions.GetClientActions())
        {
            if (MetaData(id).EntityPrototype?.ID is { } key)
                _actionsByPrototype.TryAdd(key, (id, comp));
        }

        var powers = new List<WGPsionicWheelPower>();
        foreach (var id in psion.Powers)
        {
            if (_proto.TryIndex(id, out var power) && (power.Page != WGPsionicPage.Undercurrent || !psion.UndercurrentBarred))
                powers.Add(WGPsionicWheelSystem.Describe(power));
        }

        Glyphs.Clear();
        var seats = WGMindLayout.Arrange(powers, psion.Primary, psion.Secondary, psion.PrimaryDepth, psion.SecondaryDepth);
        WGMindLayout.Clear(seats, _half, Chat.Translated(-_middle));
        foreach (var seat in seats)
        {
            var glyph = new WGMindGlyph { Seat = seat };
            Glyphs.Add(glyph);
            if (seat.Id == null || !_proto.TryIndex<WGPsionicPowerPrototype>(seat.Id, out var power))
                continue;

            glyph.Power = power;
            glyph.Cell.Power = power;
            if (_actionsByPrototype.TryGetValue(power.Action.Id, out var action))
            {
                glyph.Cell.Action = action.Id;
                glyph.Cell.ActionComp = action.Comp;
                glyph.Lit = action.Comp.Toggled && power.ID != Look;
                if (action.Comp.Cooldown is { } cooldown && cooldown.End > _view.Now && cooldown.End - cooldown.Start > TimeSpan.FromSeconds(1))
                {
                    glyph.Cooling = (float) ((cooldown.End - _view.Now) / (cooldown.End - cooldown.Start));
                    glyph.CoolingSeconds = (int) Math.Ceiling((cooldown.End - _view.Now).TotalSeconds);
                }
            }

            glyph.Usable = _view.Usable(glyph.Cell) && !Burnt(psion, power);
            glyph.Sign = Sign(power);
            for (var slot = 0; slot < 4; slot++)
            {
                if (_wheel.Shortcut(slot) == power.ID)
                    glyph.Reflex = slot + 1;
            }
        }
    }

    /// <summary>What burnout takes away: everything with a price, going still, and borrowing.</summary>
    private static bool Burnt(WGPsionComponent psion, WGPsionicPowerPrototype power)
    {
        return psion.BurnoutRemaining > 0f
               && (power.Cost > 0 || power.SpendsAll || power.SpendsAllOnSpot || power.ID is WGPsionics.BeStill or WGPsionics.Overdraw);
    }

    /// <summary>A power's icon without its frame, all in white. One without a sign of its own shows the icon.</summary>
    public Texture? Sign(WGPsionicPowerPrototype power)
    {
        if (power.Icon is SpriteSpecifier.Rsi icon && _cache.TryGetResource<RSIResource>(Signs, out var signs)
            && signs.RSI.TryGetState(icon.RsiState, out var state))
            return state.Frame0;

        return power.Icon == null ? null : _sprite.Frame0(power.Icon);
    }

    private void RefreshPeople(EntityUid owner)
    {
        People.Clear();
        var map = Transform(owner).MapID;
        var here = _transform.GetWorldPosition(owner);
        var query = EntityQueryEnumerator<MobStateComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var sprite, out var xform))
        {
            if (uid == owner || xform.MapID != map || !sprite.Visible || HasComp<StealthComponent>(uid)
                || (_transform.GetWorldPosition(xform) - here).LengthSquared() > PersonRange * PersonRange
                || _container.IsEntityOrParentInContainer(uid, xform: xform))
                continue;

            var rate = mob.CurrentState switch { MobState.Alive => 1.1f, MobState.Critical => 0.45f, _ => 0f };
            var beat = State.Calm ? 0.95f : 0.85f + 0.35f * MathF.Pow(0.5f + 0.5f * MathF.Sin(State.Time * rate * 3.1f + uid.Id), 5f);
            if (rate == 0f)
                beat = 0.5f;
            if (!Hears(WGMindListen.People) && Listen != WGMindListen.Movement)
                beat *= 0.35f;
            if (Hot is { Kind: WGMindSpotKind.Person } over && over.Entity == uid)
                beat *= 1.25f;
            People.Add((uid, sprite, beat));
        }
    }

    /// <summary>How brightly a contact stands out: it rings as a pulse passes, and dies away again.</summary>
    internal float Ringing(EntityUid uid, WGFieldBand bands)
    {
        var heard = Listen != WGMindListen.People && (_look.Band & bands) != 0;
        var strength = _ringing.GetValueOrDefault(uid);
        if (!heard)
            return 0.2f;
        if ((bands & WGFieldBand.Critical) != 0 && !State.Calm)
            strength *= 0.65f + 0.5f * Math.Abs(MathF.Sin(State.Time * 9f) * MathF.Sin(State.Time * 2.3f));
        return Hot is { Kind: WGMindSpotKind.Contact } over && over.Entity == uid || _look.Trace == GetNetEntity(uid) ? 1.45f : strength;
    }

    /// <summary>Loud things that happened lately on a map, with how long ago in seconds.</summary>
    internal IEnumerable<(WGUndertowRipple Ripple, float Age)> Echoes(MapId map)
    {
        foreach (var (ripple, heard) in _look.Ripples)
        {
            var age = ripple.Age + (float) (_timing.RealTime - heard).TotalSeconds;
            if (age < 120f && GetEntity(ripple.Map) is { Valid: true } uid && TryComp(uid, out TransformComponent? xform) && xform.MapID == map)
                yield return (ripple, age);
        }
    }

    private void RefreshSpots(WGPsionComponent psion, EntityUid owner)
    {
        Spots.Clear();
        // Only the last frame can contribute to the pulse, even on a long walk through a station.
        (_lastRinging, _ringing) = (_ringing, _lastRinging);
        _ringing.Clear();
        var map = Transform(owner).MapID;
        if (State.Place == WGMindPlace.Room)
        {
            var echoes = 0;
            foreach (var (ripple, _) in Echoes(map))
            {
                Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Echo, At = ToMind(ripple.Position), Index = echoes++ * 8 + (int) ripple.Kind });
            }

            if (_look.Sample is { } sample)
            {
                foreach (var mark in sample.Contacts)
                {
                    if (!_look.Locate(mark, out var world, out var relative, false) || GetEntity(mark.Target) is not { Valid: true } uid)
                        continue;

                    var at = ToMind(world);
                    var far = (at - _middle).Length();
                    var behind = State.Ripple - far;
                    var wave = State.Calm ? 0.34f : behind is > -3f and < 200f && State.Ripple > 0f ? MathF.Exp(-Math.Max(0f, behind) / 60f) : 0f;
                    var level = mark.Strength == 0 || (mark.Bands & WGFieldBand.Critical) != 0
                        ? 0.72f
                        : 0.45f + 0.57f * mark.Strength / WGFieldSignature.Steps;
                    var was = _lastRinging.GetValueOrDefault(uid, level);
                    _ringing[uid] = was + (level + wave * 0.6f - was) * 0.25f;
                    Spots.Add(new WGMindSpot
                    {
                        Kind = WGMindSpotKind.Contact, At = at, Entity = uid, Bands = mark.Bands, Strength = mark.Strength,
                    });
                }
            }

            foreach (var (uid, _, _) in People)
            {
                Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Person, At = ToMind(_transform.GetWorldPosition(uid)), Entity = uid, Half = new Vector2(13f, 18f) });
            }

            foreach (var (uid, view) in _shrines.Views)
            {
                if (view.Shown > 0f && Transform(uid).MapID == map)
                    Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Shrine, At = ToMind(_transform.GetWorldPosition(uid)) + ShrineRise, Entity = uid, Half = new Vector2(24f, 34f) });
            }

            var stands = _transform.GetWorldPosition(owner);
            for (var i = 0; i < _lanterns.Lanterns.Count; i++)
            {
                var lantern = _lanterns.Lanterns[i];
                if (lantern.Shown * _lanterns.Shown > 0.3f)
                    Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Lantern, At = ToMind(stands + lantern.From) - new Vector2(0f, 4f), Index = i, Half = new Vector2(16f, 13f) });
            }

            var count = 0;
            foreach (var mind in _echo.Minds)
            {
                if (GetEntity(mind.Map) is not { Valid: true } on || !TryComp(on, out TransformComponent? xform) || xform.MapID != map)
                    continue;

                Spots.Add(new WGMindSpot
                {
                    Kind = WGMindSpotKind.Mind, At = ToMind(mind.Position), Index = count++ * 8 + (int) mind.State, Colour = WGPsionicEchoSystem.Light(mind.State),
                    Beat = mind.State switch { WGPsionicMindState.Calm => 1f, WGPsionicMindState.Dying => 0.4f, _ => 2.2f },
                    Marked = mind.Marked, Half = new Vector2(13f, 18f),
                });
            }

            foreach (var glow in _look.Glows)
            {
                var uid = GetEntity(glow.Entity);
                var known = uid.Valid && TryComp(uid, out TransformComponent? xform) && xform.MapID == map;
                if (!known && (GetEntity(glow.Map) is not { Valid: true } on || !TryComp(on, out TransformComponent? there) || there.MapID != map))
                    continue;

                Spots.Add(new WGMindSpot
                {
                    Kind = WGMindSpotKind.Esper, At = ToMind(known ? _transform.GetWorldPosition(uid) : glow.Position), Entity = uid,
                    Colour = glow.Colour, Hollow = glow.Sunk, Half = new Vector2(13f, 18f),
                });
            }
        }

        foreach (var glyph in Glyphs)
        {
            if (State.Place == (glyph.Seat.Arch ? WGMindPlace.Under : WGMindPlace.Self))
                Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Power, At = _overlay.Place(glyph.Seat), Glyph = glyph, Half = new Vector2(glyph.Power == null ? 10f : 15f) });
        }

        if (State.Place == WGMindPlace.Under)
        {
            for (var rank = 1; rank <= WGPsionicRanks.Max; rank++)
            {
                var drop = WGMindLayout.RankDrop(rank, psion.Rank, _half.Y);
                if (rank != Math.Max(1, psion.Rank) || psion.Rank == 0)
                    Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Rank, Index = rank, At = _middle + new Vector2(0f, drop), Half = new Vector2(24f, 13f) });
            }

            if (Shrine is { } shrine)
                Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Shrine, At = shrine, Half = new Vector2(20f) });
        }

        if (State.Place == WGMindPlace.Habits)
        {
            for (var i = 0; i < Hues.Length; i++)
            {
                Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Hue, Index = i, At = _middle + WGMindLayout.Flame(i, Hues.Length, _half), Half = new Vector2(13f, 15f) });
            }
        }

        Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Body, At = _middle, Half = new Vector2(11f, 17f) });
        if (Cat is { } cat)
            Spots.Add(new WGMindSpot { Kind = WGMindSpotKind.Cat, At = cat, Half = new Vector2(10f, 8f) });
    }

    /// <summary>Where the pull of the nearest shrine shows: on the side it is really on, or waiting below while a trial does and there is none on this map.</summary>
    internal Vector2? Shrine
    {
        get
        {
            if (LocalPsion is not { } psion || psion.ShrineAt == null && !psion.TrialReady)
                return null;

            var reach = new Vector2(Math.Min(_half.X - 34f, _half.Y * 1.25f), _half.Y * 0.6f);
            if (psion.ShrineAt is not { } at)
                return _middle + new Vector2(reach.X, _half.Y * 0.42f);

            var towards = ToMind(at) - _middle;
            return towards.LengthSquared() < 1f ? _middle + new Vector2(reach.X, 0f) : _middle + Vector2.Normalize(towards) * reach;
        }
    }

    private Vector2 ToMind(Vector2 world) => Vector2.Transform(world, _toMind);

    private void RefreshPointer(float seconds)
    {
        var before = Hot;
        Hot = null;
        if (_words is not { } words || !words.Pointed)
        {
            if (before != null)
                Hush();
            return;
        }

        var pointer = ToMind(_eye.PixelToMap(_ui.MousePositionScaled.Position * words.UIScale).Position);
        var nearest = float.MaxValue;
        foreach (var spot in Spots)
        {
            var far = (spot.At - pointer).LengthSquared();
            if (!spot.Covers(pointer) || far >= nearest || spot.Kind == WGMindSpotKind.Person && !Seen(spot.Entity))
                continue;

            nearest = far;
            Hot = spot;
        }

        if (before == null != (Hot == null) || before != null && Hot != null && !before.Same(Hot))
            Hush();

        var lean = State.Calm || _size.X <= 0f ? Vector2.Zero : new Vector2(pointer.X / _size.X - 0.5f, pointer.Y / _size.Y - 0.5f) * new Vector2(7f, 5f);
        Lean += (lean - Lean) * Math.Min(1f, seconds * 4f);
    }

    /// <summary>Whether a shrine is close enough to lay a hand on.</summary>
    private bool Touches(EntityUid shrine)
    {
        return _owner is { } owner && Exists(shrine)
            && _transform.InRange(Transform(owner).Coordinates, Transform(shrine).Coordinates, WGPsionicShrineComponent.Reach);
    }

    private bool Seen(EntityUid uid) => _owner is { } owner && _examine.InRangeUnOccluded(owner, uid, PersonRange);

    /// <summary>The words and the chat take up some of the picture, given in screen pixels.</summary>
    internal void Written(UIBox2 words, UIBox2 chat)
    {
        Words = ToMind(words, new Vector2(8f, 5f));
        Chat = ToMind(chat, Vector2.Zero);
    }

    private UIBox2 ToMind(UIBox2 box, Vector2 margin)
    {
        if (box.Width <= 0f)
            return default;

        var a = ToMind(_eye.PixelToMap(box.TopLeft).Position);
        var b = ToMind(_eye.PixelToMap(box.BottomRight).Position);
        return new UIBox2(Vector2.Min(a, b) - margin, Vector2.Max(a, b) + margin);
    }

    private void RefreshFlights(WGPsionComponent psion, float seconds)
    {
        for (var i = _held; i < psion.Holds; i++)
        {
            var angle = _random.NextSingle() * MathF.Tau;
            Flights.Add(new WGMindFlight { From = _middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * _half, To = _middle - new Vector2(0f, 8f), Inward = true });
        }

        _held = psion.Holds;
        for (var i = Flights.Count - 1; i >= 0; i--)
        {
            Flights[i].Done += seconds * 1.8f;
            if (Flights[i].Done > 1f || State.Calm)
                Flights.RemoveAt(i);
        }

        if (_reaching is not { Power: { } power })
            return;

        _reachIn -= seconds;
        if (_reachIn > 0f)
            return;

        Open();
        if (_wheel.Activate(power.ID))
            Say(Loc.GetString("wg-mind-reach"), Loc.GetString("wg-mind-reach-plain", ("name", Loc.GetString(power.Name))), 2.4f);
    }

    private void RefreshCat(float seconds)
    {
        _catIn -= seconds;
        if (_catIn > 0f)
            return;

        if (Cat != null || State.Place == WGMindPlace.Habits)
        {
            Cat = null;
            _catIn = 12f + _random.NextSingle() * 16f;
            return;
        }

        var side = _random.NextSingle() < 0.5f ? -1f : 1f;
        Cat = new Vector2(MathF.Floor(_middle.X + side * _half.X * 0.74f), MathF.Floor(_middle.Y + _half.Y * (0.2f + _random.NextSingle() * 0.25f)));
        _catIn = 7f;
    }

    // Sense, and the ordinary interface.

    /// <summary>Sense is on while the eyes are shut, and off again after if it was off before. An action asked for too soon is asked for again.</summary>
    private void SettleLook(float seconds)
    {
        if (!_ownLook)
            return;

        // Being picked up has already turned it off.
        if (_wheel.Carried)
        {
            _ownLook = false;
            return;
        }

        var wanted = Inside;
        if (_look.Looking == wanted)
        {
            _lookRetry = 0f;
            if (!wanted)
                _ownLook = false;
            return;
        }

        _lookRetry -= seconds;
        if (_lookRetry > 0f)
            return;

        _lookRetry = SettleSeconds;
        if (!_wheel.Activate(Look))
            _ownLook = wanted;
    }
}
