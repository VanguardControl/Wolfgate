using System.Linq;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.CombatMode;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Echo;

// What Read does to the one person it is used on: scraps of what they last said and heard, and what they mean to do.
public sealed partial class WGPsionicReadSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private LanguageSystem _languages = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicLastWordsSystem _said = default!;

    private static readonly SoundSpecifier HarmSound = new SoundPathSpecifier("/Audio/_WG/Remade/dread/menace_growl_2.ogg");

    /// <summary>How far back a scrap of memory goes, and how many of them come.</summary>
    private static readonly TimeSpan Remembers = TimeSpan.FromMinutes(3);
    private const int MostScraps = 3;

    /// <summary>The time between two scraps.</summary>
    private static readonly TimeSpan ScrapEvery = TimeSpan.FromSeconds(1.8);

    /// <summary>How long after striking at somebody it still shows who that was.</summary>
    private static readonly TimeSpan MeantFor = TimeSpan.FromSeconds(6);

    /// <summary>How much of what was said is left of a scrap.</summary>
    private const float Left = 0.6f;

    private void InitializeMark()
    {
        SubscribeLocalEvent<WGPsionicReadMarkComponent, ComponentShutdown>(OnMarkShutdown);
        SubscribeLocalEvent<WGPsionicReadUponComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGPsionicReadUponComponent, ShotAttemptedEvent>(OnShot);
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPowerUsed);
        SubscribeLocalEvent<WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>Marks one person for the psion, for this long, and shows Read toggled while it lasts.</summary>
    public void Mark(EntityUid psion, EntityUid target, TimeSpan time)
    {
        RemComp<WGPsionicReadMarkComponent>(psion);
        var mark = AddComp<WGPsionicReadMarkComponent>(psion);
        mark.Target = target;
        mark.Until = _timing.CurTime + time;
        mark.Scraps = new Queue<string>(Scraps(psion, target));
        mark.NextScrap = _timing.CurTime + ScrapEvery;
        EnsureComp<WGPsionicReadUponComponent>(target);
        SetToggled(psion, true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-read-felt"), target, target);
        Watch((psion, mark));
    }

    /// <summary>Who the psion has marked, if anyone.</summary>
    public EntityUid? Marked(EntityUid psion)
    {
        return TryComp<WGPsionicReadMarkComponent>(psion, out var mark) ? mark.Target : null;
    }

    /// <summary>What a psion catches of what somebody lately said and heard, the oldest first, in pieces.</summary>
    public List<string> Scraps(EntityUid psion, EntityUid target)
    {
        var scraps = _said.HeardBy(target, Remembers)
            .Where(said => said.Speaker != psion && (said.Speaker == target || _languages.CanUnderstand(target, said.Language)))
            .TakeLast(MostScraps)
            .Select(said => Loc.GetString(said.Speaker == target ? "wg-psionics-read-said" : "wg-psionics-read-heard", ("words", Tear(said.Words))))
            .ToList();
        if (scraps.Count == 0)
            scraps.Add(Loc.GetString("wg-psionics-read-blank"));

        return scraps;
    }

    /// <summary>Leaves about this much of what somebody said, never nothing, with a gap wherever words are lost.</summary>
    private string Tear(string words)
    {
        var all = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sure = _random.Next(Math.Max(1, all.Length));
        var kept = new List<string>();
        var gap = false;
        for (var i = 0; i < all.Length; i++)
        {
            if (i != sure && !_random.Prob(Left))
            {
                gap = true;
                continue;
            }

            kept.Add(gap ? $"..{all[i]}" : all[i]);
            gap = false;
        }

        return string.Join(' ', kept) + (gap ? ".." : string.Empty);
    }

    /// <summary>Whether somebody means harm: they have gone into harm mode.</summary>
    public bool MeansHarm(EntityUid uid)
    {
        return _combat.IsInCombatMode(uid);
    }

    /// <summary>Who somebody last struck or shot at, if it was only now. Until they do, nobody can know.</summary>
    public EntityUid? Means(EntityUid uid)
    {
        return TryComp<WGPsionicReadUponComponent>(uid, out var upon) && upon.Victim is { } victim && _timing.CurTime < upon.VictimUntil
            && !TerminatingOrDeleted(victim) ? victim : null;
    }

    private void OnAttack(Entity<WGPsionicReadUponComponent> ent, ref AttackAttemptEvent args)
    {
        Turn(ent, args.Target);
    }

    private void OnShot(Entity<WGPsionicReadUponComponent> ent, ref ShotAttemptedEvent args)
    {
        Turn(ent, args.Used.Comp.Target);
    }

    private void OnPowerUsed(ref WGPsionicPowerUsedEvent args)
    {
        if (args.Power.Hostile && TryComp<WGPsionicReadUponComponent>(args.Psion, out var upon))
            Turn((args.Psion, upon), args.Target);
    }

    private void Turn(Entity<WGPsionicReadUponComponent> ent, EntityUid? on)
    {
        if (on is not { } victim || victim == ent.Owner || !HasComp<MobStateComponent>(victim))
            return;

        ent.Comp.Victim = victim;
        ent.Comp.VictimUntil = _timing.CurTime + MeantFor;
    }

    /// <summary>Tells a psion the next scrap, and the moment whoever they read means harm.</summary>
    private void Watch(Entity<WGPsionicReadMarkComponent> ent)
    {
        var harm = MeansHarm(ent.Comp.Target);
        if (harm && !ent.Comp.Harm)
        {
            _audio.PlayGlobal(HarmSound, ent, AudioParams.Default.WithVolume(-4f));
            _popup.PopupEntity(Loc.GetString("wg-psionics-read-harm", ("name", Identity.Name(ent.Comp.Target, EntityManager, ent))), ent, ent, PopupType.LargeCaution);
        }

        ent.Comp.Harm = harm;
        if (_timing.CurTime < ent.Comp.NextScrap || !ent.Comp.Scraps.TryDequeue(out var scrap))
            return;

        ent.Comp.NextScrap = _timing.CurTime + ScrapEvery;
        _chat.PrivateOver(ent, ent.Comp.Target, scrap, CompOrNull<WGPsionComponent>(ent)?.Colour ?? WGPsionics.FieldBlue);
    }

    /// <summary>The mark is in no file, but a button that was lit for it would stay so.</summary>
    private void OnLetGo(ref WGPsionicLetGoEvent args)
    {
        RemComp<WGPsionicReadMarkComponent>(args.Psion);
        SetToggled(args.Psion, false);
    }

    private void OnMarkShutdown(Entity<WGPsionicReadMarkComponent> ent, ref ComponentShutdown args)
    {
        SetToggled(ent, false);
        var others = EntityQueryEnumerator<WGPsionicReadMarkComponent>();
        while (others.MoveNext(out var uid, out var mark))
        {
            if (uid != ent.Owner && mark.Target == ent.Comp.Target)
                return;
        }

        RemComp<WGPsionicReadUponComponent>(ent.Comp.Target);
    }
}

/// <summary>The one person a psion has marked with Read, and until when.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPsionicReadMarkComponent : Component
{
    [ViewVariables]
    public EntityUid Target;

    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Whether they meant harm when it last looked.</summary>
    [ViewVariables]
    public bool Harm;

    /// <summary>What of their memory is still to come.</summary>
    [ViewVariables]
    public Queue<string> Scraps = new();

    [ViewVariables]
    public TimeSpan NextScrap;
}

/// <summary>Somebody a psion is reading.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPsionicReadUponComponent : Component
{
    /// <summary>Who they last struck or shot at, and for how long that still shows.</summary>
    [ViewVariables]
    public EntityUid? Victim;

    [ViewVariables]
    public TimeSpan VictimUntil;
}
