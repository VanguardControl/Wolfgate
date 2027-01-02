using System.Linq;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Wolfmed.Examine;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>
/// Staunch: one part of a body stops bleeding, inside and out, for as long as a psion holds it shut. Nothing is healed: it
/// bleeds again when they let go, unless somebody has treated it by then.
/// </summary>
public sealed partial class WGPsionicStaunchSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicFocusSystem _focus = default!;
    [Dependency] private WGPsionicMendSystem _mend = default!;
    [Dependency] private WolfmedStasisSystem _stasis = default!;
    [Dependency] private WolfmedVisualInspectionSystem _look = default!;
    [Dependency] private WoundSystem _wounds = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> Power = "WGPsionicStaunch";

    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicFocusEndedEvent>(OnFocusEnded);
        SubscribeLocalEvent<WGPsionicStaunchedComponent, BodyPartRemovedEvent>(OnPartRemoved);
        SubscribeLocalEvent<WGPsionicStaunchedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPsionicStaunchedComponent, WGShardBodyLoadedEvent>(OnLoaded);
    }

    /// <summary>Holds shut the part a psion is aiming at, or else the one bleeding worst. False, with why, if nothing bleeds.</summary>
    public bool Hold(EntityUid psion, EntityUid target, float range, float drain, out string? refusal)
    {
        refusal = null;

        // What this psion already holds there would count as dry, so they let go of it first.
        if (TryComp<WGPsionicStaunchedComponent>(target, out var before) && before.Held.ContainsValue(psion))
            _focus.End(psion);

        if (Pick(psion, target) is not { } part)
        {
            refusal = Loc.GetString("wg-psionics-staunch-nothing");
            return false;
        }

        _focus.Begin(psion, Power, target, Longest, target != psion, range, drain: drain, toggles: true);
        EnsureComp<WGPsionicStaunchedComponent>(target).Held[part] = psion;
        EnsureComp<WolfmedBleedHeldComponent>(part);
        _stasis.RefreshBleeding(target);

        var name = _look.PartName(part, Comp<BodyPartComponent>(part));
        _popup.PopupEntity(Loc.GetString("wg-psionics-staunch-felt", ("part", name)), target, target, PopupType.Medium);
        if (psion != target)
            _popup.PopupEntity(Loc.GetString("wg-psionics-staunch-held", ("part", name)), target, psion);
        return true;
    }

    /// <summary>What a part loses each second, inside and out.</summary>
    public float Flow(EntityUid part)
    {
        var flow = 0f;
        foreach (var wound in _wounds.GetWounds(part))
        {
            flow += CompOrNull<WoundBleedingComponent>(wound)?.CurrentRate ?? 0f;
            if (wound.Comp.State == WoundState.Open && TryComp<WoundInternalBleedingComponent>(wound, out var inside))
                flow += inside.Rate * inside.Severity.Float();
        }

        return flow;
    }

    private EntityUid? Pick(EntityUid psion, EntityUid target)
    {
        EntityUid? worst = null;
        var most = 0f;
        foreach (var (part, comp) in _body.GetBodyChildren(target))
        {
            var flow = HasComp<WolfmedBleedHeldComponent>(part) ? 0f : Flow(part);
            if (flow <= 0f)
                continue;

            if (_mend.IsAimedAt(psion, comp))
                return part;

            if (flow <= most)
                continue;

            most = flow;
            worst = part;
        }

        return worst;
    }

    private void OnFocusEnded(ref WGPsionicFocusEndedEvent args)
    {
        if (args.Power != Power || args.Target is not { } target || !TryComp<WGPsionicStaunchedComponent>(target, out var staunched))
            return;

        foreach (var (part, psion) in staunched.Held.ToArray())
        {
            if (psion == args.Psion)
                LetGo((target, staunched), part);
        }
    }

    private void LetGo(Entity<WGPsionicStaunchedComponent> body, EntityUid part)
    {
        body.Comp.Held.Remove(part);
        if (!TerminatingOrDeleted(part))
            RemComp<WolfmedBleedHeldComponent>(part);

        if (body.Comp.Held.Count == 0)
            RemComp<WGPsionicStaunchedComponent>(body);

        if (TerminatingOrDeleted(body))
            return;

        _stasis.RefreshBleeding(body);
        if (TerminatingOrDeleted(part) || Flow(part) <= 0f)
            return;

        _popup.PopupEntity(Loc.GetString("wg-psionics-staunch-gone", ("part", _look.PartName(part, Comp<BodyPartComponent>(part)))),
            body, body, PopupType.MediumCaution);
    }

    /// <summary>Whoever held them shut isn't where the body comes out.</summary>
    private void OnLoaded(Entity<WGPsionicStaunchedComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        foreach (var part in ent.Comp.Held.Keys.ToArray())
        {
            LetGo(ent, part);
        }
    }

    /// <summary>What was being held came off.</summary>
    private void OnPartRemoved(Entity<WGPsionicStaunchedComponent> ent, ref BodyPartRemovedEvent args)
    {
        if (ent.Comp.Held.TryGetValue(args.Part, out var psion))
            _focus.End(psion);
    }

    private void OnExamined(Entity<WGPsionicStaunchedComponent> ent, ref ExaminedEvent args)
    {
        foreach (var (part, psion) in ent.Comp.Held)
        {
            if (!TryComp<BodyPartComponent>(part, out var comp))
                continue;

            var colour = CompOrNull<WGPsionComponent>(psion)?.Colour ?? WGPsionics.FieldBlue;
            args.PushMarkup(Loc.GetString("wg-psionics-staunch-examine",
                ("who", ent.Owner), ("part", _look.PartName(part, comp)), ("colour", colour.ToHex())));
        }
    }
}
