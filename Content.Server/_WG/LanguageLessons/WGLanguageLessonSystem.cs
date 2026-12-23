using System.Diagnostics.CodeAnalysis;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.PlayerAsk;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.LanguageLessons;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Traits;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.LanguageLessons;

/// <summary>
/// Language lessons between two players: one asks, the other agrees, and after enough spaced lessons the pupil
/// understands the language for the rest of the round without speaking it.
/// </summary>
public sealed partial class WGLanguageLessonSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How far the teacher can shift before the lesson ends, in tiles.</summary>
    private const float TeacherShift = 0.3f;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/comment-dots.svg.192dpi.png"));

    /// <summary>Every language a trait gives.</summary>
    private readonly HashSet<string> _sold = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLanguageLearnerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGLessonRequestComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGLessonComponent, DoAfterAttemptEvent<WGLessonDoAfterEvent>>(OnLessonAttempt);
        SubscribeLocalEvent<WGLessonComponent, WGLessonDoAfterEvent>(OnLessonEnded);
        SubscribeLocalEvent<WGLessonRecordComponent, MindGotAddedEvent>(OnMindAdded);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadSold();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<TraitPrototype>())
            LoadSold();
    }

    private void LoadSold()
    {
        _sold.Clear();
        foreach (var trait in _prototypes.EnumeratePrototypes<TraitPrototype>())
        {
            if (trait.LanguagesUnderstood != null)
                _sold.UnionWith(trait.LanguagesUnderstood);
        }
    }

    private void OnGetVerbs(Entity<WGLanguageLearnerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<ActorComponent>(args.Target))
            return;

        var teacher = args.Target;
        foreach (var language in _language.GetSpokenLanguages(teacher))
        {
            if (!CanTeach(teacher, language, ent.Comp.Rules) || _language.CanUnderstand(ent.Owner, language))
                continue;

            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString("wg-lesson-verb", ("language", _prototypes.Index(language).Name)),
                Message = Loc.GetString("wg-lesson-verb-desc", ("lessons", ent.Comp.Rules.Lessons)),
                Icon = Icon,
                Act = () => TryRequest(ent, ent, teacher, language, ent.Comp.Rules),
            });
        }
    }

    /// <summary>Whether someone speaks a language well enough to teach it under these rules.</summary>
    public bool CanTeach(EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        if (!_language.CanSpeak(teacher, language) || rules.SoldAsTrait && !_sold.Contains(language.Id))
            return false;

        return !rules.NativeTeacher
               || Prototype(teacher) is { } proto
               && proto.TryComp<LanguageKnowledgeComponent>(out var born, _factory)
               && born.SpokenLanguages.Contains(language);
    }

    /// <summary>One of the two asks the other for a lesson. <paramref name="asker"/> is the pupil or the teacher.</summary>
    public bool TryRequest(EntityUid asker, EntityUid pupil, EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        if (!CanStart(asker, pupil, teacher, language, rules, out var reason))
        {
            _popup.PopupEntity(reason, asker, asker);
            return false;
        }

        var asked = asker == pupil ? teacher : pupil;
        if (!_ask.TryAsk(asker, asked, rules.Alert, rules.AskTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-lesson-asked", ("other", Identity.Entity(asked, EntityManager))), asker, asker);
            return false;
        }

        var request = EnsureComp<WGLessonRequestComponent>(asker);
        request.Pupil = pupil;
        request.Teacher = teacher;
        request.Language = language;
        request.Rules = rules;

        var name = _prototypes.Index(language).Name;
        _popup.PopupEntity(Loc.GetString("wg-lesson-request-self", ("other", Identity.Entity(asked, EntityManager))), asker, asker);
        _popup.PopupEntity(
            Loc.GetString(asker == pupil ? "wg-lesson-request-teacher" : "wg-lesson-request-pupil",
                ("other", Identity.Entity(asker, EntityManager)), ("language", name)),
            asker,
            asked);
        return true;
    }

    private void OnAccepted(Entity<WGLessonRequestComponent> ent, ref WGAskAcceptedEvent args)
    {
        var (pupil, teacher, language, rules) = (ent.Comp.Pupil, ent.Comp.Teacher, ent.Comp.Language, ent.Comp.Rules);
        // An older question to someone else may still be open.
        if (args.Alert != rules.Alert || args.Asked != (ent.Owner == pupil ? teacher : pupil))
            return;

        RemComp<WGLessonRequestComponent>(ent);
        if (!CanStart(ent, pupil, teacher, language, rules, out var reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            _popup.PopupEntity(Loc.GetString("wg-lesson-cannot"), args.Asked, args.Asked);
            return;
        }

        TryStartLesson(pupil, teacher, language, rules);
    }

    private bool CanStart(
        EntityUid asker,
        EntityUid pupil,
        EntityUid teacher,
        ProtoId<LanguagePrototype> language,
        WGLessonRules rules,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        var other = Identity.Entity(asker == pupil ? teacher : pupil, EntityManager);
        var record = GetRecord(pupil);
        if (!CanTeach(teacher, language, rules))
            reason = Loc.GetString("wg-lesson-no-teacher");
        else if (_language.CanUnderstand(pupil, language))
            reason = Loc.GetString("wg-lesson-known");
        else if (!_mind.TryGetMind(pupil, out _, out _) || HasComp<WGLessonComponent>(pupil))
            reason = Loc.GetString("wg-lesson-busy");
        else if (record?.Language is { } current && (current.Id != language.Id || record.Learned))
            reason = Loc.GetString("wg-lesson-one-language", ("language", _prototypes.Index(current).Name));
        else if (record != null && _timing.CurTime < record.NextLesson)
            reason = Loc.GetString("wg-lesson-too-soon", ("minutes", (int) Math.Ceiling((record.NextLesson - _timing.CurTime).TotalMinutes)));
        else if (!_interaction.InRangeUnobstructed(pupil, teacher, rules.Range))
            reason = Loc.GetString("wg-lesson-far", ("other", other));
        else if (!_blocker.CanInteract(pupil, teacher) || !_blocker.CanConsciouslyPerformAction(teacher) || !_blocker.CanSpeak(teacher))
            reason = Loc.GetString("wg-lesson-unable");

        return reason == null;
    }

    private WGLessonRecordComponent? GetRecord(EntityUid pupil)
    {
        return _mind.TryGetMind(pupil, out var mind, out _) ? CompOrNull<WGLessonRecordComponent>(mind) : null;
    }

    private void TryStartLesson(EntityUid pupil, EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        var lesson = EnsureComp<WGLessonComponent>(pupil);
        lesson.Teacher = teacher;
        lesson.Language = language;
        lesson.Rules = rules;
        lesson.TeacherAt = Transform(teacher).Coordinates;

        var args = new DoAfterArgs(EntityManager, pupil, rules.Length, new WGLessonDoAfterEvent(), pupil, teacher, showTo: teacher)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = rules.Range,
            AttemptFrequency = AttemptFrequency.EveryTick,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(args))
        {
            RemComp<WGLessonComponent>(pupil);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-lesson-start"), pupil, pupil);
        _popup.PopupEntity(Loc.GetString("wg-lesson-start"), teacher, teacher);
    }

    private void OnLessonAttempt(Entity<WGLessonComponent> ent, ref DoAfterAttemptEvent<WGLessonDoAfterEvent> args)
    {
        var teacher = ent.Comp.Teacher;
        if (!_transform.InRange(Transform(teacher).Coordinates, ent.Comp.TeacherAt, TeacherShift)
            || !_blocker.CanConsciouslyPerformAction(teacher))
            args.Cancel();
    }

    private void OnLessonEnded(Entity<WGLessonComponent> ent, ref WGLessonDoAfterEvent args)
    {
        var (teacher, language, rules) = (ent.Comp.Teacher, ent.Comp.Language, ent.Comp.Rules);
        RemComp<WGLessonComponent>(ent);

        if (args.Cancelled || !_mind.TryGetMind(ent, out var mind, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-lesson-stopped"), ent, ent);
            if (!TerminatingOrDeleted(teacher))
                _popup.PopupEntity(Loc.GetString("wg-lesson-stopped"), teacher, teacher);
            return;
        }

        var record = EnsureComp<WGLessonRecordComponent>(mind);
        record.Language = language;
        record.Lessons++;
        record.NextLesson = _timing.CurTime + rules.Spacing;
        record.Learned = record.Lessons >= rules.Lessons;

        var name = _prototypes.Index(language).Name;
        if (record.Learned)
        {
            _language.AddLanguage(ent, language, addSpoken: false, addUnderstood: true);
            _popup.PopupEntity(Loc.GetString("wg-lesson-learned", ("language", name)), ent, ent, PopupType.Medium);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("wg-lesson-done",
                ("language", name), ("done", record.Lessons), ("lessons", rules.Lessons), ("minutes", (int) rules.Spacing.TotalMinutes)), ent, ent);
        }

        _popup.PopupEntity(Loc.GetString("wg-lesson-done-teacher", ("done", record.Lessons), ("lessons", rules.Lessons)), teacher, teacher);
    }

    /// <summary>A new body in the same round still understands what its player learned.</summary>
    private void OnMindAdded(Entity<WGLessonRecordComponent> ent, ref MindGotAddedEvent args)
    {
        var body = args.Container.Owner;
        if (ent.Comp is { Learned: true, Language: { } language } && HasComp<LanguageKnowledgeComponent>(body))
            _language.AddLanguage(body, language, addSpoken: false, addUnderstood: true);
    }
}
