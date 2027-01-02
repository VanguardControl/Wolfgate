using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Undercurrent;

/// <summary>
/// The Undercurrent: small, private effects between a psion and someone who has said yes. It suggests and never
/// controls, costs nothing, and every use is checked here: consent on both sides, who has been shut out, who has
/// just been in a fight, and how often.
/// </summary>
public sealed partial class WGUndercurrentSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedConsentSystem _consent = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private WGPsionicChatHooks _lines = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    /// <summary>"Psions may reach me": the gentle half, and the door to the rest.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> Gentle = "WGPsionicUndercurrent";

    /// <summary>Thoughts, urges and touch. Needs <see cref="Adult"/> as well, for both people.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> Suggestions = "WGPsionicSuggestions";

    public static readonly ProtoId<ConsentTogglePrototype> AskFirst = "WGPsionicAskFirst";

    /// <summary>The stored ID of the Adult content master switch.</summary>
    public static readonly ProtoId<ConsentTogglePrototype> Adult = "GenitalMarkings";

    /// <summary>A reach lets go when the two are further apart than this.</summary>
    public const float Range = 14f;
    private const float FaintStrength = 0.28f;
    private const float ClearStrength = 0.55f;
    private const string Slips = "wg-undercurrent-slips";

    /// <summary>Nothing starts on someone who was hurt or fired a weapon this recently.</summary>
    public static readonly TimeSpan FightLock = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(2);

    /// <summary>How long a psion who was shaken off can't reach for that person. The texts say two minutes.</summary>
    public static readonly TimeSpan ShakePause = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan UrgeTime = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan FeelingTime = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan UpdateEvery = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, WGUndercurrentPickEui> _pickers = new();

    /// <summary>Who shut whom out for the round, by player: whoever comes back in a new body is still shut out.</summary>
    private readonly HashSet<(NetUserId Who, NetUserId Psion)> _shutOut = new();
    private readonly List<EntityUid> _slipped = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<WGUndercurrentGuardComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGUndercurrentGuardComponent, EntityConsentToggleUpdatedEvent>(OnConsentChanged);
        SubscribeLocalEvent<WGUndercurrentGuardComponent, ComponentShutdown>(OnGuardShutdown);
        SubscribeLocalEvent<WGPsionicReachComponent, ComponentShutdown>(OnReachShutdown);
        SubscribeLocalEvent<WGNoiseEvent>(OnNoise);
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPowerUsed);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnPsionRemoved);
        SubscribeLocalEvent<WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _shutOut.Clear());
        SubscribeNetworkEvent<WGUndercurrentShakeOffEvent>(OnShakeOff);
        SubscribeNetworkEvent<WGUndercurrentGoAlongEvent>(OnGoAlong);
        SubscribeNetworkEvent<WGUndercurrentCutThreadEvent>(OnCutThread);
    }

    /// <summary>
    /// Reach: settles a psion's attention on one person, or lets go if they are already held. False, and the usual
    /// line, whenever the person can't be reached, whatever the reason: nobody learns another player's settings.
    /// </summary>
    public bool Reach(Entity<WGPsionComponent> psion, EntityUid target, out string? refusal)
    {
        refusal = null;
        if (TryComp<WGPsionicReachComponent>(psion, out var held) && (held.Target == target || target == psion.Owner))
        {
            Release(psion, "wg-undercurrent-let-go");
            return true;
        }

        if (target == psion.Owner)
            return false;

        if (!_consent.HasConsent(psion.Owner, Gentle))
        {
            refusal = Loc.GetString("wg-undercurrent-refuse-closed");
            return false;
        }

        var now = _timing.CurTime;
        if (!Open(psion, target, now))
            return false;

        Release(psion);
        var guard = Comp<WGUndercurrentGuardComponent>(target);
        if (_consent.HasConsent(target, AskFirst) && !guard.LetIn.Contains(psion))
        {
            Ask(psion, target, guard, now);
            return false;
        }

        Settle(psion, target, guard);
        return true;
    }

    /// <summary>Opens a psion's picker for one power, on the person they have reached.</summary>
    public bool OpenPicker(Entity<WGPsionComponent> psion, WGUndercurrentKind kind, out string? refusal)
    {
        refusal = null;
        if (!TryComp<WGPsionicReachComponent>(psion, out var reach))
        {
            refusal = Loc.GetString("wg-undercurrent-refuse-no-reach");
            return false;
        }

        if (Deep(kind) && !Deeper(psion))
        {
            refusal = Loc.GetString("wg-undercurrent-refuse-closed-suggestions");
            return false;
        }

        if (!MayUse(psion, reach.Target, kind, _timing.CurTime) || !TryComp<ActorComponent>(psion, out var actor))
            return false;

        ClosePicker(psion);
        var eui = new WGUndercurrentPickEui(this, psion, kind, Identity.Name(reach.Target, EntityManager, psion), psion.Comp.Colour);
        _pickers[psion] = eui;
        _eui.OpenEui(eui, actor.PlayerSession);
        return true;
    }

    /// <summary>One use of an Undercurrent power, as picked. Everything is checked again here.</summary>
    public void Use(EntityUid psion, WGUndercurrentKind kind, WGUndercurrentPickMessage msg)
    {
        if (!TryComp<WGPsionComponent>(psion, out var comp)
            || comp.UndercurrentBarred
            || !_cfg.GetCVar(WGPsionicsCVars.Enabled)
            || !_cfg.GetCVar(WGPsionicsCVars.Undercurrent)
            || !TryComp<WGPsionicReachComponent>(psion, out var reach))
        {
            return;
        }

        var target = reach.Target;
        var now = _timing.CurTime;
        if (msg.Stop)
        {
            if (kind == WGUndercurrentKind.Thread)
                CutThread(target, psion);
            else if (kind == WGUndercurrentKind.Tint)
                TakeTint(target, psion);

            return;
        }

        if (!MayUse(psion, target, kind, now))
        {
            Tell(psion, "wg-psionics-nothing-to-hold");
            return;
        }

        var guard = Comp<WGUndercurrentGuardComponent>(target);
        if (guard.Next.TryGetValue((psion, kind), out var next) && now < next)
        {
            Tell(psion, "wg-undercurrent-refuse-pace");
            return;
        }

        var under = EnsureComp<WGUndercurrentComponent>(target);
        var name = FormattedMessage.EscapeText(Name(psion));
        string logged;
        switch (kind)
        {
            case WGUndercurrentKind.Tint:
                if (!Enum.IsDefined(msg.Pattern))
                    return;

                under.TintColour = msg.Colour.WithAlpha(1f);
                under.TintPattern = msg.Pattern;
                under.TintStrength = msg.Clear ? ClearStrength : FaintStrength;
                under.TintUntil = now + Seconds(msg.Seconds, WGUndercurrentLimits.MinTint, WGUndercurrentLimits.MaxTint);
                guard.TintFrom = psion;
                logged = $"{msg.Colour.ToHexNoAlpha()}, {msg.Pattern}, {(msg.Clear ? "clear" : "faint")}";
                break;

            case WGUndercurrentKind.Thread:
                var at = _transform.GetMapCoordinates(psion);
                under.ThreadColour = comp.Colour;
                under.ThreadName = Name(psion);
                under.ThreadAt = at.Position;
                under.ThreadMap = (int) at.MapId;
                under.ThreadUntil = now + Seconds(msg.Seconds, WGUndercurrentLimits.MinThread, WGUndercurrentLimits.MaxThread);
                guard.ThreadFrom = psion;
                logged = $"{(under.ThreadUntil - now).TotalSeconds:0} s";
                break;

            case WGUndercurrentKind.Thought:
                if (!Option(msg.Option, kind, out var frame))
                    return;

                var words = Clean(msg.Words);
                if (words.Length == 0)
                {
                    Tell(psion, "wg-undercurrent-refuse-words");
                    return;
                }

                logged = Loc.GetString(frame.Line, ("words", words), ("psion", name));
                Send(target, comp.Colour, logged);
                break;

            case WGUndercurrentKind.Urge:
                if (!Option(msg.Option, kind, out var urge))
                    return;

                logged = Loc.GetString(urge.Line, ("psion", name));
                Send(target, comp.Colour, logged);
                under.Urge = urge.ID;
                under.UrgeFrom = Name(psion);
                under.UrgeUntil = now + UrgeTime;
                guard.UrgeFrom = psion;
                break;

            case WGUndercurrentKind.Feeling:
                if (!Option(msg.Option, kind, out var feeling))
                    return;

                logged = Loc.GetString(feeling.Line, ("psion", name));
                Send(target, comp.Colour, logged);
                under.FeelingColour = (feeling.Colour ?? comp.Colour).WithAlpha(1f);
                under.FeelingUntil = now + FeelingTime;
                guard.FeelingFrom = psion;
                break;

            case WGUndercurrentKind.Touch:
                if (!Option(msg.Option, kind, out var touch))
                    return;

                logged = Loc.GetString(touch.Line, ("psion", name));
                Send(target, comp.Colour, logged);
                break;

            default:
                return;
        }

        guard.Next[(psion, kind)] = now + Pace(kind);
        Dirty(target, under);
        Tell(psion, "wg-undercurrent-sent");
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low,
            $"{ToPrettyString(psion):player} used the Undercurrent on {ToPrettyString(target):target}: {kind}: {logged}");
    }

    /// <summary>The answer to the card a psion's first reach put in front of someone.</summary>
    public void Answered(EntityUid psion, EntityUid target, WGUndercurrentAnswer answer)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(target, out var guard) || !guard.Asking.Remove(psion))
            return;

        if (answer == WGUndercurrentAnswer.Never)
            ShutOut((target, guard), psion);

        if (answer != WGUndercurrentAnswer.LetThem)
            return;

        guard.LetIn.Add(psion);
        if (HasComp<WGPsionComponent>(psion)
            && !HasComp<WGPsionicReachComponent>(psion)
            && _consent.HasConsent(psion, Gentle)
            && Open(psion, target, _timing.CurTime))
        {
            Settle(psion, target, guard);
        }
    }

    /// <summary>
    /// Ends a psion's reach. What they put on the person goes with it, except a thread, which runs out by itself
    /// unless <paramref name="thread"/> is set.
    /// </summary>
    public bool Release(EntityUid psion, string? line = null, bool thread = false)
    {
        if (!TryComp<WGPsionicReachComponent>(psion, out var reach))
            return false;

        var target = reach.Target;
        RemComp<WGPsionicReachComponent>(psion);
        if (thread)
            CutThread(target, psion);

        ClosePicker(psion);
        if (line != null)
            Tell(psion, line);

        return true;
    }

    /// <summary>
    /// Ends everything on someone at once and keeps every psion behind it out, for <see cref="ShakePause"/> or, with
    /// <paramref name="shutOut"/>, for the round. They only learn that the person is out of reach.
    /// </summary>
    public void ShakeOff(EntityUid uid, bool shutOut = false)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(uid, out var guard))
            return;

        var behind = new HashSet<EntityUid>(guard.Reachers);
        if (guard.ThreadFrom is { } threaded)
            behind.Add(threaded);

        if (behind.Count == 0)
            return;

        foreach (var psion in behind)
        {
            // Someone who wants to be asked first is asked again.
            guard.LetIn.Remove(psion);
            if (shutOut)
            {
                ShutOut((uid, guard), psion);
                _adminLog.Add(LogType.WGPsionics, LogImpact.Low,
                    $"{ToPrettyString(uid):player} shut {ToPrettyString(psion):psion} out of the Undercurrent for the round");
            }
            else
            {
                guard.ShakenUntil[psion] = _timing.CurTime + ShakePause;
                _adminLog.Add(LogType.WGPsionics, LogImpact.Low,
                    $"{ToPrettyString(uid):player} shook {ToPrettyString(psion):psion} off in the Undercurrent");
            }
        }

        ClearAll(uid, "wg-undercurrent-out-of-reach");
        Tell(uid, shutOut ? "wg-undercurrent-shut-out" : "wg-undercurrent-shaken");
    }

    /// <summary>Someone was hurt, fired or was attacked: everything of the Undercurrent on them and from them ends.</summary>
    public void Fought(EntityUid uid)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(uid, out var guard))
            return;

        guard.Fought = true;
        guard.LastFight = _timing.CurTime;
        Withdraw(uid);
    }

    /// <summary>Whether a psion holds a reach on this person now.</summary>
    public bool IsReaching(EntityUid psion, EntityUid target)
    {
        return TryComp<WGPsionicReachComponent>(psion, out var reach) && reach.Target == target;
    }

    /// <summary>A psion's own words made safe to show: one line, no markup, no links, no longer than the cap.</summary>
    public static string Clean(string? words)
    {
        if (string.IsNullOrWhiteSpace(words))
            return string.Empty;

        var builder = new StringBuilder();
        foreach (var word in words.Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Contains("://")
                || word.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                || word.Contains("discord.gg", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var start = builder.Length;
            if (start > 0)
                builder.Append(' ');

            var kept = false;
            foreach (var c in word)
            {
                if (char.IsControl(c) || c is '[' or ']' or '"')
                    continue;

                builder.Append(c);
                kept = true;
            }

            if (!kept)
                builder.Length = start;
        }

        if (builder.Length > WGUndercurrentLimits.MaxWords)
            builder.Length = WGUndercurrentLimits.MaxWords;

        return FormattedMessage.EscapeText(builder.ToString().Trim());
    }

    internal void PickerClosed(EntityUid psion, WGUndercurrentPickEui eui)
    {
        if (_pickers.TryGetValue(psion, out var open) && open == eui)
            _pickers.Remove(psion);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateEvery;
        _slipped.Clear();
        var reaches = EntityQueryEnumerator<WGPsionicReachComponent>();
        while (reaches.MoveNext(out var uid, out var reach))
        {
            if (TerminatingOrDeleted(reach.Target) || _bodies.IsDead(reach.Target) || _bodies.IsCarried(uid) || !InReach(uid, reach.Target))
                _slipped.Add(uid);
        }

        foreach (var uid in _slipped)
        {
            Release(uid, Slips);
        }

        var threads = EntityQueryEnumerator<WGUndercurrentGuardComponent, WGUndercurrentComponent>();
        while (threads.MoveNext(out var uid, out var guard, out var under))
        {
            if (guard.ThreadFrom is not { } from)
                continue;

            if (now >= under.ThreadUntil || TerminatingOrDeleted(from))
            {
                guard.ThreadFrom = null;
                under.ThreadUntil = TimeSpan.Zero;
                Dirty(uid, under);
                continue;
            }

            var at = _transform.GetMapCoordinates(from);
            if (at.Position == under.ThreadAt && (int) at.MapId == under.ThreadMap)
                continue;

            under.ThreadAt = at.Position;
            under.ThreadMap = (int) at.MapId;
            Dirty(uid, under);
        }
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        EnsureComp<WGUndercurrentGuardComponent>(args.Entity);
    }

    private void OnDamaged(Entity<WGUndercurrentGuardComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Fought(ent);
    }

    private void OnNoise(ref WGNoiseEvent args)
    {
        if ((args.Kind & WGNoiseKind.Gunfire) != 0 && args.User is { } user)
            Fought(user);
    }

    private void OnPowerUsed(ref WGPsionicPowerUsedEvent args)
    {
        if (!args.Power.Hostile)
            return;

        Fought(args.Psion);
        if (args.Target is { } target)
            Fought(target);
    }

    private void OnPsionRemoved(ref WGPsionRemovedEvent args)
    {
        Release(args.Psion, null, true);
        CutThreadsFrom(args.Psion);
    }

    private void OnLetGo(ref WGPsionicLetGoEvent args)
    {
        Release(args.Psion, null, true);
        CutThreadsFrom(args.Psion);
    }

    private void OnConsentChanged(Entity<WGUndercurrentGuardComponent> ent, ref EntityConsentToggleUpdatedEvent args)
    {
        var id = args.ConsentToggleProtoId;
        if (args.NewState != "on" && (id == Gentle || id == Suggestions || id == Adult))
            Withdraw(ent);
    }

    private void OnGuardShutdown(Entity<WGUndercurrentGuardComponent> ent, ref ComponentShutdown args)
    {
        foreach (var eui in ent.Comp.Asking.Values.ToArray())
        {
            eui.Close();
        }

        foreach (var psion in ent.Comp.Reachers)
        {
            RemCompDeferred<WGPsionicReachComponent>(psion);
        }
    }

    private void OnReachShutdown(Entity<WGPsionicReachComponent> ent, ref ComponentShutdown args)
    {
        var target = ent.Comp.Target;
        if (TerminatingOrDeleted(target) || !TryComp<WGUndercurrentGuardComponent>(target, out var guard))
            return;

        var psion = ent.Owner;
        guard.Reachers.Remove(psion);
        if (!TryComp<WGUndercurrentComponent>(target, out var under))
            return;

        under.Reaching = Names(guard);
        if (guard.TintFrom == psion)
        {
            guard.TintFrom = null;
            under.TintUntil = TimeSpan.Zero;
        }

        if (guard.FeelingFrom == psion)
        {
            guard.FeelingFrom = null;
            under.FeelingUntil = TimeSpan.Zero;
        }

        if (guard.UrgeFrom == psion)
        {
            guard.UrgeFrom = null;
            under.Urge = null;
            under.UrgeUntil = TimeSpan.Zero;
        }

        Dirty(target, under);
    }

    private void OnShakeOff(WGUndercurrentShakeOffEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid)
            ShakeOff(uid, msg.ShutOut);
    }

    private void OnCutThread(WGUndercurrentCutThreadEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid)
            CutThread(uid, null, "wg-undercurrent-thread-cut");
    }

    private void OnGoAlong(WGUndercurrentGoAlongEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid
            || !TryComp<WGUndercurrentComponent>(uid, out var under)
            || under.Urge is not { } id
            || _timing.CurTime >= under.UrgeUntil)
        {
            return;
        }

        var from = under.UrgeFrom;
        under.Urge = null;
        under.UrgeUntil = TimeSpan.Zero;
        Dirty(uid, under);
        if (TryComp<WGUndercurrentGuardComponent>(uid, out var guard))
            guard.UrgeFrom = null;

        // The ordinary emote path, so it is shown and logged like any emote they typed themselves.
        if (_proto.TryIndex(id, out var urge) && urge.Emote is { } emote)
        {
            _chat.TrySendInGameICMessage(uid, Loc.GetString(emote, ("psion", from)), InGameICChatType.Emote,
                ChatTransmitRange.Normal, player: args.SenderSession);
        }
    }

    /// <summary>Whether a psion's reach can hold someone. Every reason it can't reads the same to the psion.</summary>
    private bool Open(EntityUid psion, EntityUid target, TimeSpan now)
    {
        if (!HasComp<ConsentComponent>(target)
            || _bodies.IsDead(target)
            || _bodies.IsCarried(psion)
            || !_consent.HasConsent(target, Gentle)
            || !InReach(psion, target))
        {
            return false;
        }

        var guard = EnsureComp<WGUndercurrentGuardComponent>(target);
        return !IsShutOut((target, guard), psion)
            && !(guard.ShakenUntil.TryGetValue(psion, out var until) && now < until)
            && !Fighting(guard, now)
            && (!TryComp<WGUndercurrentGuardComponent>(psion, out var own) || !Fighting(own, now));
    }

    private bool IsShutOut(Entity<WGUndercurrentGuardComponent> ent, EntityUid psion)
    {
        return ent.Comp.ShutOut.Contains(psion)
            || PlayerOf(ent) is { } who && PlayerOf(psion) is { } from && _shutOut.Contains((who, from));
    }

    private void ShutOut(Entity<WGUndercurrentGuardComponent> ent, EntityUid psion)
    {
        ent.Comp.ShutOut.Add(psion);
        if (PlayerOf(ent) is { } who && PlayerOf(psion) is { } from)
            _shutOut.Add((who, from));
    }

    private NetUserId? PlayerOf(EntityUid uid)
    {
        if (TryComp<ActorComponent>(uid, out var actor))
            return actor.PlayerSession.UserId;

        return _minds.TryGetMind(uid, out _, out var mind) ? mind.UserId : null;
    }

    private bool MayUse(EntityUid psion, EntityUid target, WGUndercurrentKind kind, TimeSpan now)
    {
        return _consent.HasConsent(psion, Gentle)
            && Open(psion, target, now)
            && (!Deep(kind) || Deeper(psion) && Deeper(target));
    }

    /// <summary>The powers that need the second toggle and Adult content, on both sides.</summary>
    private static bool Deep(WGUndercurrentKind kind)
    {
        return kind is WGUndercurrentKind.Thought or WGUndercurrentKind.Urge or WGUndercurrentKind.Touch;
    }

    private bool Deeper(EntityUid uid)
    {
        return _consent.HasConsent(uid, Gentle) && _consent.HasConsent(uid, Suggestions) && _consent.HasConsent(uid, Adult);
    }

    private static bool Fighting(WGUndercurrentGuardComponent guard, TimeSpan now)
    {
        return guard.Fought && now < guard.LastFight + FightLock;
    }

    private bool InReach(EntityUid psion, EntityUid target)
    {
        var a = _transform.GetMapCoordinates(psion);
        var b = _transform.GetMapCoordinates(target);
        return a.MapId == b.MapId && (a.Position - b.Position).LengthSquared() <= Range * Range;
    }

    private void Ask(EntityUid psion, EntityUid target, WGUndercurrentGuardComponent guard, TimeSpan now)
    {
        if (guard.Asking.ContainsKey(psion)
            || guard.AskAgain.TryGetValue(psion, out var again) && now < again
            || !TryComp<ActorComponent>(target, out var actor))
        {
            return;
        }

        var eui = new WGUndercurrentAskEui(this, psion, target, Name(psion));
        guard.Asking[psion] = eui;
        guard.AskAgain[psion] = now + AskAgainAfter;
        _eui.OpenEui(eui, actor.PlayerSession);
    }

    private void Settle(EntityUid psion, EntityUid target, WGUndercurrentGuardComponent guard)
    {
        EnsureComp<WGPsionicReachComponent>(psion).Target = target;
        guard.Reachers.Add(psion);
        var under = EnsureComp<WGUndercurrentComponent>(target);
        under.Reaching = Names(guard);
        Dirty(target, under);
        _popup.PopupEntity(Loc.GetString("wg-undercurrent-settles", ("name", Identity.Name(target, EntityManager, psion))), psion, psion);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low,
            $"{ToPrettyString(psion):player} reached {ToPrettyString(target):target} through the Undercurrent");
    }

    /// <summary>Ends everything of the Undercurrent that touches someone, as the one reached and as the one reaching.</summary>
    private void Withdraw(EntityUid uid)
    {
        ClearAll(uid, Slips);
        Release(uid, Slips, true);
        CutThreadsFrom(uid);
    }

    /// <summary>Ends everything the Undercurrent has on someone, from every psion.</summary>
    private void ClearAll(EntityUid target, string line)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(target, out var guard))
            return;

        CutThread(target, null, line);
        foreach (var psion in guard.Reachers.ToArray())
        {
            Release(psion, line);
        }
    }

    private void CutThread(EntityUid target, EntityUid? from = null, string? line = null)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(target, out var guard)
            || guard.ThreadFrom is not { } psion
            || from != null && from != psion)
        {
            return;
        }

        guard.ThreadFrom = null;
        if (TryComp<WGUndercurrentComponent>(target, out var under))
        {
            under.ThreadUntil = TimeSpan.Zero;
            Dirty(target, under);
        }

        // A psion who also holds a reach is told once, by whatever ends the reach.
        if (line != null && !IsReaching(psion, target))
            Tell(psion, line);
    }

    private void CutThreadsFrom(EntityUid psion)
    {
        var query = EntityQueryEnumerator<WGUndercurrentGuardComponent>();
        while (query.MoveNext(out var uid, out var guard))
        {
            if (guard.ThreadFrom == psion)
                CutThread(uid, psion);
        }
    }

    private void TakeTint(EntityUid target, EntityUid psion)
    {
        if (!TryComp<WGUndercurrentGuardComponent>(target, out var guard)
            || guard.TintFrom != psion
            || !TryComp<WGUndercurrentComponent>(target, out var under))
        {
            return;
        }

        guard.TintFrom = null;
        under.TintUntil = TimeSpan.Zero;
        Dirty(target, under);
    }

    private void ClosePicker(EntityUid psion)
    {
        if (_pickers.Remove(psion, out var eui))
            eui.Close();
    }

    private List<string> Names(WGUndercurrentGuardComponent guard)
    {
        var names = new List<string>();
        foreach (var psion in guard.Reachers)
        {
            if (!TerminatingOrDeleted(psion))
                names.Add(Name(psion));
        }

        return names;
    }

    private bool Option(string? id, WGUndercurrentKind kind, [NotNullWhen(true)] out WGUndercurrentOptionPrototype? option)
    {
        option = null;
        return id != null && _proto.TryIndex(id, out option) && option.Kind == kind;
    }

    /// <summary>A line of the Undercurrent in someone's chat: italic, in the psion's colour, behind a small hex.</summary>
    private void Send(EntityUid target, Color colour, string line)
    {
        _lines.Private(target, Loc.GetString("wg-undercurrent-line", ("colour", colour.ToHexNoAlpha()), ("line", line)));
    }

    private void Tell(EntityUid uid, string line)
    {
        _popup.PopupEntity(Loc.GetString(line), uid, uid, PopupType.Small);
    }

    private static TimeSpan Seconds(float seconds, float min, float max)
    {
        return TimeSpan.FromSeconds(float.IsFinite(seconds) ? Math.Clamp(seconds, min, max) : min);
    }

    /// <summary>How long before the same psion may use the same power on the same person again.</summary>
    private static TimeSpan Pace(WGUndercurrentKind kind)
    {
        return TimeSpan.FromSeconds(kind switch
        {
            WGUndercurrentKind.Thought or WGUndercurrentKind.Urge => 30,
            WGUndercurrentKind.Feeling => 20,
            WGUndercurrentKind.Touch => 10,
            _ => 3,
        });
    }
}
