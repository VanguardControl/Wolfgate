using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Echo;

/// <summary>
/// Vigil: one person who has said yes. The psion knows which way they are and how badly they're doing until either of them
/// ends it.
/// </summary>
public sealed partial class WGPsionicVigilSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPsionicAskSystem _ask = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicReadSystem _read = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    public const string Vigil = "WGPsionicVigil";
    private static readonly ProtoId<AlertPrototype> Alert = "WGPsionicVigil";

    /// <summary>Somebody has to move this far, in tiles, before the psion is told again where they are.</summary>
    private const float Step = 0.5f;

    private static readonly TimeSpan Period = TimeSpan.FromSeconds(0.5);

    private readonly List<EntityUid> _ending = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicVigilComponent, WGPsionicEntityActionEvent>(OnAgain, before: new[] { typeof(WGPsionicsSystem) });
        SubscribeLocalEvent<WGPsionicVigilComponent, WGPsionRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<WGPsionicVigilComponent, WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<WGPsionicVigilComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicWatchedOverComponent, WGPsionicVigilAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGPsionicWatchedOverComponent, ComponentShutdown>(OnWatchedShutdown);
    }

    /// <summary>Asks somebody whether the psion may keep a vigil over them. What it cost comes back if they say no.</summary>
    public bool Ask(EntityUid psion, EntityUid target, int spent, out string? refusal)
    {
        refusal = null;
        if (psion == target || _bodies.IsDead(target) || !_ask.Ask(psion, target, "vigil", yes => Answered(psion, target, spent, yes)))
        {
            refusal = Loc.GetString("wg-psionics-vigil-cannot");
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-psionics-vigil-asked", ("name", Identity.Name(target, EntityManager, psion))), psion, psion);
        return true;
    }

    private void Answered(EntityUid psion, EntityUid target, int spent, bool yes)
    {
        if (TerminatingOrDeleted(psion) || !TryComp<WGPsionComponent>(psion, out var comp))
            return;

        if (yes)
        {
            Keep(psion, target);
            return;
        }

        _psionics.SetHolds((psion, comp), comp.Holds + spent, comp.Debt);
        _popup.PopupEntity(Loc.GetString("wg-psionics-vigil-no"), psion, psion);
    }

    /// <summary>Begins a vigil, ending any other this psion kept.</summary>
    public void Keep(EntityUid psion, EntityUid target)
    {
        RemComp<WGPsionicVigilComponent>(psion);
        var vigil = AddComp<WGPsionicVigilComponent>(psion);
        vigil.Watched = target;
        vigil.Name = Identity.Name(target, EntityManager, psion);
        EnsureComp<WGPsionicWatchedOverComponent>(target).By.Add(psion);
        _alerts.ShowAlert(target, Alert);
        SetToggled(psion, true);
        Feel((psion, vigil), true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-vigil-yes", ("name", vigil.Name)), psion, psion);
    }

    /// <summary>Who a psion is keeping a vigil over, if anyone.</summary>
    public EntityUid? WatchedBy(EntityUid psion)
    {
        return CompOrNull<WGPsionicVigilComponent>(psion)?.Watched;
    }

    /// <summary>Used again on the same person, it ends, for nothing.</summary>
    private void OnAgain(Entity<WGPsionicVigilComponent> ent, ref WGPsionicEntityActionEvent args)
    {
        if (args.Handled || args.Power != Vigil || args.Target != ent.Comp.Watched)
            return;

        args.Handled = true;
        End(ent, "wg-psionics-vigil-ended");
    }

    private void OnRemoved(Entity<WGPsionicVigilComponent> ent, ref WGPsionRemovedEvent args)
    {
        RemCompDeferred<WGPsionicVigilComponent>(ent);
    }

    private void OnLetGo(Entity<WGPsionicVigilComponent> ent, ref WGPsionicLetGoEvent args)
    {
        RemComp<WGPsionicVigilComponent>(ent);
    }

    private void OnShutdown(Entity<WGPsionicVigilComponent> ent, ref ComponentShutdown args)
    {
        SetToggled(ent, false);
        var watched = ent.Comp.Watched;
        if (!TryComp<WGPsionicWatchedOverComponent>(watched, out var over) || !over.By.Remove(ent) || over.By.Count > 0)
            return;

        RemCompDeferred<WGPsionicWatchedOverComponent>(watched);
    }

    private void OnWatchedShutdown(Entity<WGPsionicWatchedOverComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent, Alert);
    }

    private void OnAlert(Entity<WGPsionicWatchedOverComponent> ent, ref WGPsionicVigilAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ending.Clear();
        _ending.AddRange(ent.Comp.By);
        foreach (var psion in _ending)
        {
            End(psion, "wg-psionics-vigil-sent-away");
        }

        _popup.PopupEntity(Loc.GetString("wg-psionics-vigil-alone"), ent, ent);
    }

    private void End(EntityUid psion, string line)
    {
        if (!TryComp<WGPsionicVigilComponent>(psion, out var vigil))
            return;

        var name = vigil.Name;
        RemComp<WGPsionicVigilComponent>(psion);
        _popup.PopupEntity(Loc.GetString(line, ("name", name)), psion, psion);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Period;
        var query = EntityQueryEnumerator<WGPsionicVigilComponent>();
        _ending.Clear();
        while (query.MoveNext(out var uid, out var vigil))
        {
            if (TerminatingOrDeleted(vigil.Watched) || _bodies.IsDead(uid) || CompOrNull<WGPsionComponent>(uid)?.Powers.Contains(Vigil) != true)
                _ending.Add(uid);
            else
                Feel((uid, vigil), false);
        }

        foreach (var uid in _ending)
        {
            End(uid, "wg-psionics-vigil-lost");
        }
    }

    /// <summary>Feels for them again, and tells the psion in words when they go down, die or get back up.</summary>
    private void Feel(Entity<WGPsionicVigilComponent> ent, bool first)
    {
        var vigil = ent.Comp;
        var at = _transform.GetMapCoordinates(vigil.Watched);
        var state = StateOf(vigil.Watched);
        var was = vigil.State;
        if (!first && at.MapId == vigil.Map && state == was && (at.Position - vigil.At).LengthSquared() < Step * Step)
            return;

        vigil.At = at.Position;
        vigil.Map = at.MapId;
        vigil.State = state;
        Dirty(ent);
        if (first || state == was)
            return;

        var line = state switch
        {
            WGPsionicVigilState.Dead => "wg-psionics-vigil-dead",
            WGPsionicVigilState.Dying => "wg-psionics-vigil-dying",
            _ when was >= WGPsionicVigilState.Dying => "wg-psionics-vigil-back",
            _ => null,
        };
        if (line == null)
            return;

        var words = Loc.GetString(line, ("name", vigil.Name));
        var colour = CompOrNull<WGPsionComponent>(ent)?.Colour ?? WGPsionics.FieldBlue;
        _chat.PrivateOver(ent, ent, words, colour, state >= WGPsionicVigilState.Dying ? PopupType.LargeCaution : PopupType.Medium);
    }

    private WGPsionicVigilState StateOf(EntityUid uid)
    {
        if (_bodies.IsDead(uid) || !TryComp<MobStateComponent>(uid, out var mob))
            return WGPsionicVigilState.Dead;

        return _read.StateOf((uid, mob), _timing.CurTime) switch
        {
            WGPsionicMindState.Dying => WGPsionicVigilState.Dying,
            WGPsionicMindState.Hurt or WGPsionicMindState.Afraid => WGPsionicVigilState.Hurt,
            _ => WGPsionicVigilState.Well,
        };
    }

    private void SetToggled(EntityUid psion, bool on)
    {
        if (TryComp<WGPsionComponent>(psion, out var comp) && comp.Actions.TryGetValue(Vigil, out var action))
            _actions.SetToggled(action, on);
    }
}
