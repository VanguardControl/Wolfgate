using Content.Server._WG.Psionics.Kinesis;
using Content.Server._WG.Psionics.Perception;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Strain;
using Content.Shared.Bed.Sleep;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Drowsiness;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Jittering;
using Content.Shared.Popups;
using Content.Shared.Wieldable.Components;
using Robust.Shared.ColorNaming;
using Robust.Shared.Configuration;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>
/// What an Esper can't hide when they have pushed too hard: their colour at the temples while they are burnt, hands that
/// shake after a power used through noise, and ears that ring after a great one. None of it touches how they aim.
/// </summary>
public sealed partial class WGPsionicStrainSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGFieldPerceptionSystem _fields = default!;
    [Dependency] private WGPsionicKinesisSystem _kinesis = default!;

    /// <summary>The longest a tremor can be built up to.</summary>
    private static readonly TimeSpan LongestTremor = TimeSpan.FromMinutes(3);

    /// <summary>After something slips, nothing else does for this long.</summary>
    private static readonly TimeSpan SlipRest = TimeSpan.FromSeconds(20);

    /// <summary>How many times faster hands settle at rest in the quiet, asleep or sedated.</summary>
    private const float Settling = 6f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnUsed);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<WGPsionicBleedComponent, ExaminedEvent>(OnBleedExamined);
        SubscribeLocalEvent<WGPsionicTremorComponent, ExaminedEvent>(OnTremorExamined);
    }

    /// <summary>One Esper's turn, with their Holds: what shows of their burn, and what has worn off.</summary>
    public void Tick(Entity<WGPsionComponent> ent, float seconds, TimeSpan now)
    {
        Show(ent);
        if (TryComp<WGPsionicRingingComponent>(ent, out var ringing) && (now >= ringing.Until || _fields.Isolated(ent)))
            RemCompDeferred(ent, ringing);

        if (!TryComp<WGPsionicTremorComponent>(ent, out var tremor))
            return;

        if (Settles(ent))
            tremor.Until -= TimeSpan.FromSeconds(seconds * (Settling - 1f));

        if (now < tremor.Until)
            return;

        RemCompDeferred(ent, tremor);
        _popup.PopupEntity(Loc.GetString("wg-psionics-tremor-end"), ent, ent);
    }

    /// <summary>Muffles the world for an Esper, unless they are somewhere nothing reaches them.</summary>
    public void Ring(EntityUid uid, float seconds)
    {
        if (seconds <= 0f || !HasComp<WGPsionComponent>(uid) || _fields.Isolated(uid))
            return;

        var now = _timing.CurTime;
        var until = now + TimeSpan.FromSeconds(seconds);
        var fresh = !HasComp<WGPsionicRingingComponent>(uid);
        var ringing = EnsureComp<WGPsionicRingingComponent>(uid);
        if (!fresh && ringing.Until >= until)
            return;

        ringing.Start = now;
        ringing.Until = until;
        Dirty(uid, ringing);
        if (fresh)
            _popup.PopupEntity(Loc.GetString("wg-psionics-ringing"), uid, uid);
    }

    /// <summary>Starts an Esper's hands shaking, or keeps them shaking for longer.</summary>
    public void Shake(EntityUid uid, float seconds)
    {
        if (seconds <= 0f)
            return;

        var now = _timing.CurTime;
        if (!TryComp<WGPsionicTremorComponent>(uid, out var tremor))
        {
            tremor = AddComp<WGPsionicTremorComponent>(uid);
            tremor.Until = now;
            _popup.PopupEntity(Loc.GetString("wg-psionics-tremor"), uid, uid, PopupType.SmallCaution);
        }

        var until = tremor.Until + TimeSpan.FromSeconds(seconds);
        tremor.Until = until < now + LongestTremor ? until : now + LongestTremor;
    }

    private void OnUsed(ref WGPsionicPowerUsedEvent args)
    {
        var uid = args.Psion;
        if (args.Power.Tell == WGPsionicTell.Capstone)
            Ring(uid, _cfg.GetCVar(WGPsionicsCVars.RingingSeconds));

        if (args.Cost <= 0 || !TryComp<WGPsionComponent>(uid, out var psion))
            return;

        if (TryComp<WGPsionicTremorComponent>(uid, out var tremor))
        {
            _jitter.DoJitter(uid, TimeSpan.FromSeconds(1.2), true, 4f, 6f);
            Slip((uid, tremor), args.Power);
        }

        var length = _cfg.GetCVar(WGPsionicsCVars.TremorSeconds);
        Shake(uid, psion.Quiet switch
        {
            WGPsionicQuiet.Murmur => length,
            WGPsionicQuiet.Loud or WGPsionicQuiet.Dampened => length * 2f,
            _ => 0f,
        });
    }

    /// <summary>By chance, what they carry slips: whatever Grip has, or else what is loose in their hand.</summary>
    private void Slip(Entity<WGPsionicTremorComponent> ent, WGPsionicPowerPrototype power)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextSlip || !_random.Prob(Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.TremorSlip), 0f, 1f)))
            return;

        if (power.ID != WGPsionicKinesisSystem.GripPower && _kinesis.Gripping(ent) is { } carried)
        {
            _kinesis.ReleaseGrip(ent, false);
            ent.Comp.NextSlip = now + SlipRest;
            _popup.PopupEntity(Loc.GetString("wg-psionics-tremor-slip-grip", ("item", carried)), ent, ent, PopupType.MediumCaution);
            return;
        }

        if (!TryComp<HandsComponent>(ent, out var hands) || hands.ActiveHandEntity is not { } held
            || HasComp<VirtualItemComponent>(held) || HasComp<UnremoveableComponent>(held)
            || TryComp<WieldableComponent>(held, out var wield) && wield.Wielded
            || !_hands.TryDrop(ent, held, checkActionBlocker: false, handsComp: hands))
            return;

        ent.Comp.NextSlip = now + SlipRest;
        _popup.PopupEntity(Loc.GetString("wg-psionics-tremor-slip", ("item", held)), ent, ent, PopupType.MediumCaution);
    }

    /// <summary>Being Still where it is quiet settles their hands. So does sleep, and anything that makes them drowsy.</summary>
    private bool Settles(Entity<WGPsionComponent> ent)
    {
        return ent.Comp.Still && ent.Comp.Quiet is WGPsionicQuiet.Quiet or WGPsionicQuiet.Silent
               || HasComp<SleepingComponent>(ent)
               || HasComp<DrowsinessComponent>(ent);
    }

    /// <summary>Keeps the veins at their temples in step with their burn.</summary>
    private void Show(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        var ash = psion.BurnoutRemaining > 0f;
        var grade = ash ? WGPsionComponent.MaxStrain : psion.Strain;
        if (grade <= 0)
        {
            RemCompDeferred<WGPsionicBleedComponent>(ent);
            return;
        }

        var bleed = EnsureComp<WGPsionicBleedComponent>(ent);
        if (bleed.Grade == grade && bleed.Ash == ash && bleed.Colour == psion.Colour)
            return;

        bleed.Grade = grade;
        bleed.Ash = ash;
        bleed.Colour = psion.Colour;
        Dirty(ent, bleed);
    }

    private void OnRemoved(ref WGPsionRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Psion))
            return;

        RemCompDeferred<WGPsionicBleedComponent>(args.Psion);
        RemCompDeferred<WGPsionicRingingComponent>(args.Psion);
        RemCompDeferred<WGPsionicTremorComponent>(args.Psion);
    }

    /// <summary>Their temples, to anyone close by, unless something hides their whole face.</summary>
    private void OnBleedExamined(Entity<WGPsionicBleedComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || Covered(ent))
            return;

        var colour = ent.Comp.Colour;
        var name = $"[color={colour.ToHex()}]{ColorNaming.Describe(colour, Loc)}[/color]";
        args.PushMarkup(ent.Comp.Ash
            ? Loc.GetString("wg-psionics-bleed-examine-ash", ("target", Identity.Entity(ent, EntityManager)))
            : Loc.GetString("wg-psionics-bleed-examine", ("target", Identity.Entity(ent, EntityManager)), ("grade", ent.Comp.Grade), ("colour", name)));
    }

    private void OnTremorExamined(Entity<WGPsionicTremorComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-psionics-tremor-examine", ("target", Identity.Entity(ent, EntityManager))));
    }

    private bool Covered(EntityUid uid)
    {
        var see = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, see);
        return see.Cancelled;
    }
}
