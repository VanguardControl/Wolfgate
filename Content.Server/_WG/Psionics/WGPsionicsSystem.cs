using System.Linq;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.Psionics.Progression;
using Content.Server.Administration.Logs;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Performance;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics;

/// <summary>
/// The heart of psionics: who is a psion, the Holds they carry, drawing them while still and losing them to noise, and
/// the one gate every power passes through. Draw in silence, spend in the storm.
/// </summary>
public sealed partial class WGPsionicsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private Perception.WGFieldPerceptionSystem _fields = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGDormantAugmentsSystem _dormant = default!;
    [Dependency] private WGFieldResponseSystem _responses = default!;
    [Dependency] private Persistence.WGPsionicPathwaysSystem _pathways = default!;
    [Dependency] private WGPsionicIntangibleSystem _intangible = default!;
    [Dependency] private WGPsionicProgressionSystem _progression = default!;
    [Dependency] private Strain.WGPsionicLastChanceSystem _lastChance = default!;
    [Dependency] private Strain.WGPsionicStrainSystem _strain = default!;
    [Dependency] private Clothing.WGEsperClothingSystem _clothing = default!;

    private static readonly ProtoId<AlertCategoryPrototype> HoldsCategory = "WGPsionicHolds";
    private static readonly ProtoId<AlertPrototype> AstralAlert = "WGPsionicAstral";

    /// <summary>How often each psion's Holds are worked out.</summary>
    private const float TickSeconds = 0.5f;

    /// <summary>Moving this far from where they went still ends the draw.</summary>
    private const float StillSlack = 0.3f;
    private static readonly TimeSpan ChromeCheck = TimeSpan.FromSeconds(10);

    private readonly List<WGPsionicPowerPrototype> _wanted = new();
    private readonly List<WGPsionicPowerPrototype> _modes = new();

    /// <summary>Powers that stand in for a ship-scale one, and are never earned on their own.</summary>
    private readonly HashSet<string> _variants = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPsionComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGPsionComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGPsionComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WGPsionComponent, WGPsionicHoldsAlertEvent>(OnAlertClicked);
        SubscribeLocalEvent<WGNoiseEvent>(OnNoise);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeNetworkEvent<WGPsionicSetColourEvent>(OnSetColour);
        SubscribeLocalEvent<WGPsionComponent, Content.Shared._WG.Psionics.Perception.WGOpenEsperActionEvent>(OnOpenEsper);
        InitializeCast();
        FindVariants();
        Subs.CVar(_cfg, WGPsionicsCVars.ShipScale, _ => RefreshAll());
        Subs.CVar(_cfg, WGPsionicsCVars.Undercurrent, _ => RefreshAll());
    }

    private void OnStartup(Entity<WGPsionComponent> ent, ref ComponentStartup args)
    {
        (ent.Comp.PrimaryDepth, ent.Comp.SecondaryDepth) = Depths(ent.Comp);
        ent.Comp.Holds = Math.Clamp(ent.Comp.Holds, 0, Capacity(ent.Comp));
        _actions.AddAction(ent.Owner, ref ent.Comp.EsperAction, "WGActionEsperPanel");
        _actions.AddAction(ent.Owner, ref ent.Comp.EyesAction, "WGActionEsperEyes");
        RefreshPowers(ent);
        UpdateAlert(ent);
        // A body out of a file is Astral already, and alerts aren't saved.
        if (ent.Comp.Astral)
            _alerts.ShowAlert(ent, AstralAlert);

        _dormant.SetDormant(ent, true);
    }

    private void OnOpenEsper(Entity<WGPsionComponent> ent, ref Content.Shared._WG.Psionics.Perception.WGOpenEsperActionEvent args)
    {
        if (args.Handled || !TryComp(ent.Owner, out Robust.Shared.Player.ActorComponent? actor))
            return;

        args.Handled = true;
        RaiseNetworkEvent(new Content.Shared._WG.Psionics.Perception.WGOpenEsperEvent(args.Eyes), actor.PlayerSession);
    }

    private void OnShutdown(Entity<WGPsionComponent> ent, ref ComponentShutdown args)
    {
        foreach (var action in ent.Comp.Actions.Values)
        {
            _actions.RemoveAction(ent.Owner, action);
        }

        if (ent.Comp.EsperAction is { } panel)
            _actions.RemoveAction(ent.Owner, panel);
        if (ent.Comp.EyesAction is { } eyes)
            _actions.RemoveAction(ent.Owner, eyes);
        ent.Comp.EsperAction = null;
        ent.Comp.EyesAction = null;
        ent.Comp.Actions.Clear();
        _alerts.ClearAlertCategory(ent, HoldsCategory);
        _alerts.ClearAlert(ent, AstralAlert);
        RemCompDeferred<WGPsionicDrawingComponent>(ent);
        if (!TerminatingOrDeleted(ent))
        {
            _dormant.SetDormant(ent, false);
            if (_dormant.HasAugments(ent))
                _popup.PopupEntity(Loc.GetString("wg-psionics-augments-back"), ent, ent);
        }

        var ev = new WGPsionRemovedEvent(ent);
        RaiseLocalEvent(ent, ref ev, true);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<WGPsionicPowerPrototype>())
            return;

        FindVariants();
        RefreshAll();
    }

    private void FindVariants()
    {
        _variants.Clear();
        foreach (var power in _proto.EnumeratePrototypes<WGPsionicPowerPrototype>())
        {
            if (power.SafeVariant is { } variant)
                _variants.Add(variant);
        }
    }

    private void OnDamaged(Entity<WGPsionComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased)
            return;

        EndStill(ent);
        var ev = new WGPsionHurtEvent(ent, args.Origin);
        RaiseLocalEvent(ent, ref ev, true);
    }

    private void OnMobState(Entity<WGPsionComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            EndStill(ent);
    }

    /// <summary>Picked up, or climbed in: they are told that nothing answers in there, and the hex goes grey until they are out.</summary>
    private void OnParentChanged(Entity<WGPsionComponent> ent, ref EntParentChangedMessage args)
    {
        if (!Initialized(ent) || TerminatingOrDeleted(ent))
            return;

        UpdateAlert(ent);
        if (_bodies.IsCarried(ent) && !_bodies.IsIncapacitated(ent))
            Refuse(ent, "wg-psionics-refuse-carried");
    }

    private void OnAlertClicked(Entity<WGPsionComponent> ent, ref WGPsionicHoldsAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ToggleStill(ent);
    }

    /// <summary>A psion who fires a gun is no longer still.</summary>
    private void OnNoise(ref WGNoiseEvent args)
    {
        if (args.User is { } user && TryComp<WGPsionComponent>(user, out var psion))
            EndStill((user, psion));
    }

    private void OnSetColour(WGPsionicSetColourEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid || !TryComp<WGPsionComponent>(uid, out var psion))
            return;

        // The colour comes from a client and goes to everyone's shaders.
        var colour = msg.Colour;
        if (!float.IsFinite(colour.R) || !float.IsFinite(colour.G) || !float.IsFinite(colour.B))
            return;

        psion.Colour = new Color(Math.Clamp(colour.R, 0f, 1f), Math.Clamp(colour.G, 0f, 1f), Math.Clamp(colour.B, 0f, 1f));
        psion.Unsaved = true;
        Dirty(uid, psion);
    }

    public bool IsPsion(EntityUid uid)
    {
        return HasComp<WGPsionComponent>(uid);
    }

    /// <summary>How many edges a psion can light.</summary>
    public int Capacity(WGPsionComponent psion)
    {
        return psion.UsableCapacity;
    }

    /// <summary>The depths a psion's rank carries. A discipline that hasn't been chosen has no depth.</summary>
    private static (int Primary, int Secondary) Depths(WGPsionComponent psion)
    {
        var (primary, secondary) = WGPsionicRanks.Depths(psion.Rank);
        return (psion.Primary == null ? 0 : primary, psion.Secondary == null ? 0 : secondary);
    }

    /// <summary>
    /// Makes someone a psion, or changes one: their rank and disciplines. Rank 0 is a latent. Null for a machine, which
    /// nothing makes one.
    /// </summary>
    public Entity<WGPsionComponent>? MakePsion(
        EntityUid uid,
        int rank = 0,
        ProtoId<WGPsionicDisciplinePrototype>? primary = null,
        ProtoId<WGPsionicDisciplinePrototype>? secondary = null)
    {
        if (_bodies.IsMachine(uid))
            return null;

        var fresh = !HasComp<WGPsionComponent>(uid);
        var psion = EnsureComp<WGPsionComponent>(uid);
        var latent = psion.Rank < WGPsionicRanks.PrimaryRank;
        psion.Rank = Math.Clamp(rank, 0, WGPsionicRanks.Max);
        if (primary != null && _proto.HasIndex(primary.Value))
            psion.Primary = primary;

        if (secondary != null && _proto.HasIndex(secondary.Value) && secondary != psion.Primary)
            psion.Secondary = secondary;

        (psion.PrimaryDepth, psion.SecondaryDepth) = Depths(psion);
        psion.Holds = Math.Min(psion.Holds, Capacity(psion));
        psion.TrialReady = false;
        psion.Unsaved = true;
        psion.Chrome = _dormant.HasAugments(uid);
        var ent = new Entity<WGPsionComponent>(uid, psion);
        RefreshPowers(ent);
        UpdateAlert(ent);
        Dirty(uid, psion);
        if (fresh)
            _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} became a psion at rank {psion.Rank}");

        if (latent && psion.Rank >= WGPsionicRanks.PrimaryRank)
        {
            var ev = new WGPsionAwakenedEvent(uid);
            RaiseLocalEvent(uid, ref ev);
        }

        return ent;
    }

    /// <summary>Changes a psion's disciplines. Null clears one, and one discipline cannot be both.</summary>
    public void SetDisciplines(
        Entity<WGPsionComponent> ent,
        ProtoId<WGPsionicDisciplinePrototype>? primary,
        ProtoId<WGPsionicDisciplinePrototype>? secondary)
    {
        var psion = ent.Comp;
        psion.Primary = primary != null && _proto.HasIndex(primary.Value) ? primary : null;
        psion.Secondary = secondary != null && _proto.HasIndex(secondary.Value) && secondary != psion.Primary ? secondary : null;
        (psion.PrimaryDepth, psion.SecondaryDepth) = Depths(psion);
        psion.Holds = Math.Min(psion.Holds, Capacity(psion));
        psion.Unsaved = true;
        RefreshPowers(ent);
        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>Takes the Undercurrent page away from one psion, or gives it back.</summary>
    public void SetUndercurrentBarred(Entity<WGPsionComponent> ent, bool barred)
    {
        if (ent.Comp.UndercurrentBarred == barred)
            return;

        ent.Comp.UndercurrentBarred = barred;
        ent.Comp.Unsaved = true;
        RefreshPowers(ent);
        Dirty(ent);
    }

    /// <summary>Appoints somebody Astral, or ends it. Only a storyteller does either.</summary>
    public void SetAstral(Entity<WGPsionComponent> ent, bool astral)
    {
        if (ent.Comp.Astral == astral)
            return;

        ent.Comp.Astral = astral;
        ent.Comp.Unsaved = true;
        if (astral)
            _alerts.ShowAlert(ent, AstralAlert);
        else
            _alerts.ClearAlert(ent, AstralAlert);

        Dirty(ent);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(ent):player} {(astral ? "was appointed" : "is no longer")} Astral");
        var ev = new WGPsionAstralEvent(ent, astral);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Takes psionics away from someone for good: whatever saved them as a psion forgets them too.</summary>
    public void RemovePsion(EntityUid uid)
    {
        if (!HasComp<WGPsionComponent>(uid))
            return;

        var ev = new WGPsionForgottenEvent(uid);
        RaiseLocalEvent(uid, ref ev, true);
        RemComp<WGPsionComponent>(uid);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} is no longer a psion");
    }

    /// <summary>Sets what a psion holds, within what they can.</summary>
    public void SetHolds(Entity<WGPsionComponent> ent, int holds, int debt = 0)
    {
        ent.Comp.Holds = Math.Clamp(holds, 0, Capacity(ent.Comp));
        ent.Comp.Debt = Math.Clamp(debt, 0, _cfg.GetCVar(WGPsionicsCVars.OverdrawMax));
        ent.Comp.Slip = 0f;
        ent.Comp.Progress = 0f;
        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>Gives a character a Keystone. Whether they can use it now is up to the panel settings and their species.</summary>
    public bool GrantKeystone(Entity<WGPsionComponent> ent, ProtoId<WGPsionicPowerPrototype> keystone)
    {
        if (!_proto.TryIndex(keystone, out var power) || power.Page != WGPsionicPage.Keystone || ent.Comp.Keystones.Contains(keystone))
            return false;

        ent.Comp.Keystones.Add(keystone);
        ent.Comp.Unsaved = true;
        RefreshPowers(ent);
        Dirty(ent);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(ent):player} was granted the Keystone {keystone}");
        return true;
    }

    public bool RevokeKeystone(Entity<WGPsionComponent> ent, ProtoId<WGPsionicPowerPrototype> keystone)
    {
        if (!ent.Comp.Keystones.Remove(keystone))
            return false;

        ent.Comp.Unsaved = true;
        RefreshPowers(ent);
        Dirty(ent);
        return true;
    }

    /// <summary>Works out every power every psion should have again, after something that changes them all.</summary>
    public void RefreshAll()
    {
        var query = EntityQueryEnumerator<WGPsionComponent>();
        while (query.MoveNext(out var uid, out var psion))
        {
            RefreshPowers((uid, psion));
        }
    }

    /// <summary>Works out which powers a psion has and gives or takes the actions behind them.</summary>
    public void RefreshPowers(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        var shipScale = _cfg.GetCVar(WGPsionicsCVars.ShipScale);
        _wanted.Clear();
        foreach (var power in _proto.EnumeratePrototypes<WGPsionicPowerPrototype>())
        {
            if (power.Parent != null || _variants.Contains(power.ID) || !Earned(ent, power))
                continue;

            var granted = power;
            if (power.ShipScale && !shipScale)
            {
                if (power.SafeVariant == null || !_proto.TryIndex(power.SafeVariant.Value, out granted))
                    continue;
            }

            if (!_wanted.Contains(granted))
                _wanted.Add(granted);
        }

        // A mode of another power comes and goes with it, so a stand-in brings its own modes.
        _modes.Clear();
        foreach (var power in _proto.EnumeratePrototypes<WGPsionicPowerPrototype>())
        {
            if (power.Parent is { } parent && Fits(ent, power) && _wanted.Any(owner => owner.ID == parent && owner.Parent == null))
                _modes.Add(power);
        }

        _wanted.AddRange(_modes);

        _wanted.Sort((a, b) => Sort(psion, a).CompareTo(Sort(psion, b)));

        foreach (var (id, action) in psion.Actions.ToArray())
        {
            if (_wanted.Any(power => power.ID == id))
                continue;

            _actions.RemoveAction(ent.Owner, action);
            psion.Actions.Remove(id);
        }

        psion.Powers.Clear();
        foreach (var power in _wanted)
        {
            psion.Powers.Add(power.ID);
            if (psion.Actions.ContainsKey(power.ID))
                continue;

            EntityUid? action = null;
            if (_actions.AddAction(ent.Owner, ref action, power.Action) && action != null)
                psion.Actions[power.ID] = action.Value;
        }

        Dirty(ent);
    }

    /// <summary>Whether a psion has earned a power by depth, or holds it as an enabled Keystone.</summary>
    private bool Earned(Entity<WGPsionComponent> ent, WGPsionicPowerPrototype power)
    {
        if (!Fits(ent, power))
            return false;

        var psion = ent.Comp;
        return power.Page switch
        {
            WGPsionicPage.Core => power.Depth <= 1,
            WGPsionicPage.Power => power.Discipline != null
                                   && (power.Discipline == psion.Primary && power.Depth <= psion.PrimaryDepth
                                       || power.Discipline == psion.Secondary && power.Depth <= psion.SecondaryDepth),
            WGPsionicPage.Keystone => psion.Keystones.Contains(power.ID) && _responses.KeystoneAllowed(power.ID),
            WGPsionicPage.Undercurrent => !psion.UndercurrentBarred && _cfg.GetCVar(WGPsionicsCVars.Undercurrent),
            _ => false,
        };
    }

    /// <summary>Whether a power is one this body can have at all.</summary>
    private bool Fits(EntityUid uid, WGPsionicPowerPrototype power)
    {
        return power.Species is not { } species || _bodies.IsSpecies(uid, species);
    }

    /// <summary>Wheel order: the core, the primary's powers by depth, the secondary's, then Keystones. A mode sits after its power.</summary>
    private int Sort(WGPsionComponent psion, WGPsionicPowerPrototype power)
    {
        var mode = 0;
        if (power.Parent is { } parent && _proto.TryIndex(parent, out var owner))
        {
            mode = 1 + Math.Clamp(power.Order, 0, 98);
            power = owner;
        }

        var group = power.Page switch
        {
            WGPsionicPage.Core => 0,
            WGPsionicPage.Keystone => 3,
            WGPsionicPage.Undercurrent => 4,
            _ => power.Discipline == psion.Primary ? 1 : 2,
        };
        return group * 10_000_000 + power.Depth * 1_000_000 + Math.Clamp(power.Order, 0, 9999) * 100 + mode;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var period = WGTickSpread.Period(_timing, TickSeconds);
        var seconds = period / (float) _timing.TickRate;
        var tick = _timing.CurTick;
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionComponent>();
        while (query.MoveNext(out var uid, out var psion))
        {
            if (WGTickSpread.Due(uid, tick, period))
                Tick((uid, psion), seconds, now);
        }
    }

    /// <summary>One psion's turn: how loud it is for them, what slips, what they draw.</summary>
    private void Tick(Entity<WGPsionComponent> ent, float seconds, TimeSpan now)
    {
        var psion = ent.Comp;
        var before = (psion.Holds, psion.Debt, psion.Quiet, psion.Still, psion.DrawRate > 0f, psion.Chrome, Stilled(psion, now));

        if (now >= psion.NextChromeCheck)
        {
            psion.NextChromeCheck = now + ChromeCheck;
            if (_bodies.IsMachine(ent))
            {
                _pathways.Sleep(ent);
                return;
            }

            _pathways.Settle(ent);
            _dormant.SetDormant(ent, true);
            psion.Chrome = _dormant.HasAugments(ent);
            if (psion.Chrome && !psion.ToldOfChrome)
                psion.ToldOfChrome = _chat.Private(ent, Loc.GetString("wg-psionics-augments-dormant"));
        }

        if (psion.Still && !StillHolds(ent))
            EndStill(ent, false);

        var field = Field(ent);
        var listen = Listen(ent);
        var felt = WGPsionicHolds.Felt(listen.Loudness, field);
        var ceiling = _cfg.GetCVar(WGPsionicsCVars.DrawCeiling);
        var floor = _cfg.GetCVar(WGPsionicsCVars.SlipFloor);
        psion.Field = MathF.Round(field, 2);
        psion.Quiet = listen.Dampened ? WGPsionicQuiet.Dampened : WGPsionicHolds.Quiet(felt, ceiling, floor);

        var recovering = Recover(ent, seconds);

        // Noise strips what they carry.
        var slip = listen.Dampened
            ? 1f / Math.Max(0.1f, _cfg.GetCVar(WGPsionicsCVars.DampenedSlipSeconds))
            : WGPsionicHolds.SlipRate(felt, _cfg.GetCVar(WGPsionicsCVars.SlipSeconds), floor);
        if (slip <= 0f || psion.Holds == 0)
        {
            psion.Slip = 0f;
        }
        else
        {
            psion.Slip += slip * seconds;
            while (psion.Slip >= 1f && psion.Holds > 0)
            {
                psion.Slip -= 1f;
                psion.Holds--;
                _popup.PopupEntity(Loc.GetString("wg-psionics-hold-slips"), ent, ent, PopupType.SmallCaution);
            }
        }

        // Stillness lights them again.
        var rate = 0f;
        var capacity = Capacity(psion);
        if (psion.Still
            && !listen.Dampened
            && !Stilled(psion, now)
            && _cfg.GetCVar(WGPsionicsCVars.Enabled)
            && WGPsionicHolds.CanDraw(psion.Holds, psion.Debt, capacity))
        {
            rate = WGPsionicHolds.DrawRate(felt, field, _cfg.GetCVar(WGPsionicsCVars.DrawSeconds), ceiling, listen.Multiplier);
            rate *= _clothing.FocusFactor(ent);
            if (psion.Strain > 0)
                rate *= 0.8f;
        }

        if (rate <= 0f)
        {
            psion.Progress = 0f;
        }
        else
        {
            psion.Progress += rate * seconds;
            while (psion.Progress >= 1f)
            {
                psion.Progress -= 1f;
                WGPsionicHolds.Draw(ref psion.Holds, ref psion.Debt, capacity);
                if (!WGPsionicHolds.CanDraw(psion.Holds, psion.Debt, capacity))
                {
                    psion.Progress = 0f;
                    rate = 0f;
                    break;
                }
            }

            _progression.Stillness(ent, seconds);
        }

        psion.DrawRate = rate;
        if (rate > 0f)
            EnsureComp<WGPsionicDrawingComponent>(ent);
        else
            RemCompDeferred<WGPsionicDrawingComponent>(ent);

        _responses.Watch(ent, seconds, now);
        _strain.Tick(ent, seconds, now);
        _lastChance.Tick(ent, now);
        _clothing.FollowLight(ent);

        var after = (psion.Holds, psion.Debt, psion.Quiet, psion.Still, rate > 0f, psion.Chrome, Stilled(psion, now));
        if (before != after || rate > 0f || recovering)
        {
            UpdateAlert(ent);
            Dirty(ent);
        }
    }

    /// <summary>True when the owner's readout needs updating. Opening the chamber removes its bonus immediately.</summary>
    private bool Recover(Entity<WGPsionComponent> ent, float seconds)
    {
        var psion = ent.Comp;
        if (psion.Strain == 0 && psion.BurnoutRemaining <= 0f)
            return false;

        var sheltered = _fields.Isolated(ent.Owner);
        // Somebody who knows them is near.
        seconds *= _coherency.Near(ent);
        if (psion.BurnoutRemaining > 0f)
        {
            var before = MathF.Ceiling(psion.BurnoutRemaining);
            psion.BurnoutRemaining = Math.Max(0f, psion.BurnoutRemaining - seconds * (sheltered ? 2f : 1f));
            if (psion.BurnoutRemaining == 0f)
            {
                psion.Strain = 0;
                _popup.PopupEntity(Loc.GetString("wg-psionics-burnout-clear"), ent, ent);
                Eased(ent);
            }
            return before != MathF.Ceiling(psion.BurnoutRemaining);
        }

        if (!psion.Still || psion.Quiet is not (WGPsionicQuiet.Quiet or WGPsionicQuiet.Silent))
            return false;

        psion.RestSeconds += seconds * (sheltered ? 2f : 1f);
        if (psion.RestSeconds < 60f)
            return false;

        psion.RestSeconds = 0f;
        psion.Strain--;
        Eased(ent);
        if (psion.Strain == 0)
            _popup.PopupEntity(Loc.GetString("wg-psionics-strain-clear"), ent, ent);
        return true;
    }

    /// <summary>Adds grades of resonance burn, no further than one of them. Rest starts over.</summary>
    public void Burn(Entity<WGPsionComponent> ent, int grades, int most = WGPsionComponent.MaxStrain)
    {
        ent.Comp.RestSeconds = 0f;
        ent.Comp.Strain = Math.Max(ent.Comp.Strain, Math.Min(ent.Comp.Strain + grades, Math.Min(most, WGPsionComponent.MaxStrain)));
        ent.Comp.Holds = Math.Min(ent.Comp.Holds, Capacity(ent.Comp));
        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>Sets how badly an Esper is burnt, for a storyteller. 0 is not at all, and anything past the worst burns them out.</summary>
    public void SetBurn(Entity<WGPsionComponent> ent, int grade)
    {
        ent.Comp.BurnoutRemaining = 0f;
        ent.Comp.Strain = 0;
        if (grade > WGPsionComponent.MaxStrain)
            BurnOut(ent);
        else
            Burn(ent, grade);
    }

    private void Eased(EntityUid uid)
    {
        var ev = new WGPsionEasedEvent(uid);
        RaiseLocalEvent(ref ev);
    }

    public static bool Stilled(WGPsionComponent psion, TimeSpan now)
    {
        return now < psion.StilledUntil;
    }

    /// <summary>Starts or stops Being Still.</summary>
    public void ToggleStill(Entity<WGPsionComponent> ent)
    {
        if (ent.Comp.Still)
            EndStill(ent);
        else
            BeginStill(ent);
    }

    /// <summary>Goes still where they stand and starts to draw, if anything lets them.</summary>
    public bool BeginStill(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        if (psion.BurnoutRemaining > 0f)
            return Refuse(ent, "wg-psionics-burnout");
        if (psion.Still)
            return true;

        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled))
            return Refuse(ent, "wg-psionics-refuse-off");

        if (_bodies.IsIncapacitated(ent))
            return false;

        if (_bodies.IsCarried(ent))
            return Refuse(ent, "wg-psionics-refuse-carried");

        if (Stilled(psion, _timing.CurTime))
            return Refuse(ent, "wg-psionics-refuse-stilled");

        if (Listen(ent).Dampened)
            return Refuse(ent, "wg-psionics-refuse-dampened");

        var xform = Transform(ent);
        psion.Still = true;
        psion.StillAt = xform.LocalPosition;
        psion.StillParent = xform.ParentUid;
        psion.Progress = 0f;
        _popup.PopupEntity(Loc.GetString("wg-psionics-still-begin"), ent, ent, PopupType.Small);
        UpdateAlert(ent);
        Dirty(ent);
        return true;
    }

    /// <summary>Stops the draw. Whatever was half-lit is lost.</summary>
    public void EndStill(Entity<WGPsionComponent> ent, bool update = true)
    {
        var psion = ent.Comp;
        if (!psion.Still)
            return;

        psion.Still = false;
        psion.Progress = 0f;
        psion.DrawRate = 0f;
        RemCompDeferred<WGPsionicDrawingComponent>(ent);
        if (!update)
            return;

        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>Whether a psion is still where they went still, and able to stay so.</summary>
    private bool StillHolds(Entity<WGPsionComponent> ent)
    {
        var xform = Transform(ent);
        return xform.ParentUid == ent.Comp.StillParent
               && (xform.LocalPosition - ent.Comp.StillAt).LengthSquared() <= StillSlack * StillSlack
               && !_bodies.IsIncapacitated(ent);
    }

    /// <summary>Shows the hex: one lit edge for each Hold, red ones for debt, grey while stilled or somebody carries them.</summary>
    private void UpdateAlert(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        var capacity = WGPsionicHolds.Capacity(psion.PrimaryDepth);
        var now = _timing.CurTime;
        int severity;
        if (Stilled(psion, now) || psion.BurnoutRemaining > 0f || _bodies.IsCarried(ent))
            severity = capacity + 3;
        else if (psion.Debt > 0)
            severity = capacity + Math.Min(psion.Debt, 2);
        else
            severity = Math.Clamp(psion.Holds, 0, capacity);

        (TimeSpan, TimeSpan)? cooldown = null;
        if (psion.DrawRate > 0f)
        {
            var whole = 1f / psion.DrawRate;
            cooldown = (now - TimeSpan.FromSeconds(whole * psion.Progress), now + TimeSpan.FromSeconds(whole * (1f - psion.Progress)));
        }

        _alerts.ShowAlert(ent, $"WGPsionicHolds{capacity}", (short) severity, cooldown);
        if (psion.Actions.TryGetValue(WGPsionics.BeStill, out var still))
            _actions.SetToggled(still, psion.Still);

        if (psion.Actions.TryGetValue(WGPsionics.Overdraw, out var overdraw))
            _actions.SetToggled(overdraw, psion.OverdrawArmed);
    }

    /// <summary>Arms or disarms overdraw: whether the next power may borrow Holds the psion doesn't have.</summary>
    public void ToggleOverdraw(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        if (psion.BurnoutRemaining > 0f)
            return;

        psion.OverdrawArmed = !psion.OverdrawArmed;
        var warning = _timing.CurTime < psion.BlackoutWindow ? "wg-psionics-overdraw-last"
            : psion.Strain > 0 ? "wg-psionics-overdraw-risk" : "wg-psionics-overdraw-armed";
        _popup.PopupEntity(Loc.GetString(psion.OverdrawArmed ? warning : "wg-psionics-overdraw-disarmed"), ent, ent,
            psion.OverdrawArmed ? PopupType.MediumCaution : PopupType.Small);
        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>A quiet word to the psion alone on why nothing happened. Always returns false.</summary>
    private bool Refuse(EntityUid uid, string message, params (string, object)[] args)
    {
        return RefuseText(uid, Loc.GetString(message, args));
    }

    /// <summary>As <see cref="Refuse"/>, with words that are already localized.</summary>
    private bool RefuseText(EntityUid uid, string text)
    {
        _popup.PopupEntity(text, uid, uid, PopupType.SmallCaution);
        return false;
    }
}

/// <summary>Raised on a psion who is no latent any more, and on one who was past that when they were made or remembered.</summary>
[ByRefEvent]
public readonly record struct WGPsionAwakenedEvent(EntityUid Psion);

/// <summary>Raised on someone, and broadcast, as they stop being a psion, so every part of the module can let go of them.</summary>
[ByRefEvent]
public readonly record struct WGPsionRemovedEvent(EntityUid Psion);

/// <summary>
/// Raised on a psion, and broadcast, when psionics is taken from them for good, before the component goes. A body
/// that is merely deleted raises only <see cref="WGPsionRemovedEvent"/>.
/// </summary>
[ByRefEvent]
public readonly record struct WGPsionForgottenEvent(EntityUid Psion);

/// <summary>Raised on a psion, and broadcast, when they were just hurt. Powers that need concentration break on it.</summary>
[ByRefEvent]
public readonly record struct WGPsionHurtEvent(EntityUid Psion, EntityUid? Origin);

/// <summary>Broadcast when somebody becomes Astral, or is no longer. A saved Astral becomes one again each round.</summary>
[ByRefEvent]
public readonly record struct WGPsionAstralEvent(EntityUid Psion, bool Astral);

/// <summary>Broadcast when a grade of somebody's strain, or their burnout, has healed.</summary>
[ByRefEvent]
public readonly record struct WGPsionEasedEvent(EntityUid Psion);
