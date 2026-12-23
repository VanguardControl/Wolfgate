using System.Diagnostics.CodeAnalysis;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Headshot;
using Content.Server._WG.PlayerAsk;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._EinsteinEngines.Language.Events;
using Content.Shared._WG.LanguageLessons;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Traits;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.LanguageLessons;

/// <summary>
/// Language lessons between two players: one asks, the other agrees, and after enough spaced lessons the pupil
/// understands the language for the rest of the round without speaking it. What they learned belongs to the player.
/// </summary>
public sealed partial class WGLanguageLessonSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private HeadshotSystem _headshot = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How far the teacher can shift before the lesson ends, in tiles.</summary>
    private const float TeacherShift = 0.3f;

    /// <summary>Slack for lessons added up as shares of the whole.</summary>
    private const float Tolerance = 0.001f;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/comment-dots.svg.192dpi.png"));

    /// <summary>Every language a trait gives.</summary>
    private readonly HashSet<string> _sold = new();

    /// <summary>What each player learns this round, whichever body they are in.</summary>
    private readonly Dictionary<NetUserId, WGLessonRecord> _records = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLanguageLearnerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGLanguageTutorComponent, GetVerbsEvent<InnateVerb>>(OnGetTutorVerbs);
        SubscribeLocalEvent<WGLessonRequestComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGLessonComponent, DoAfterAttemptEvent<WGLessonDoAfterEvent>>(OnLessonAttempt);
        SubscribeLocalEvent<WGLessonComponent, WGLessonDoAfterEvent>(OnLessonEnded);
        SubscribeLocalEvent<WGTaughtLanguageComponent, DetermineEntityLanguagesEvent>(OnDetermineLanguages);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGTaughtLanguageComponent, PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _records.Clear());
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
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User || !HasComp<ActorComponent>(args.Target)
            || !_headshot.IsFaceVisible(args.Target))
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

    /// <summary>Whether someone speaks a language well enough to teach it under these rules, and doesn't hide who they are.</summary>
    public bool CanTeach(EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        if (!_language.CanSpeak(teacher, language) || !_headshot.IsFaceVisible(teacher)
            || rules.SoldAsTrait && !_sold.Contains(language.Id) && !rules.AlsoTaught.Contains(language))
            return false;

        if (!rules.NativeTeacher)
            return TryComp<LanguageKnowledgeComponent>(teacher, out var known) && known.SpokenLanguages.Contains(language);

        return Prototype(teacher) is { } proto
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
        var before = asker == request.Pupil ? request.Teacher : request.Pupil;
        if (before != asked && _ask.TryWithdraw(asker, before, request.Rules.Alert))
            _popup.PopupEntity(Loc.GetString("wg-lesson-withdrawn", ("other", Identity.Entity(asker, EntityManager))), before, before);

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
        else if (GetPlayer(pupil) == null || HasComp<WGLessonComponent>(pupil) || asker == teacher && !_headshot.IsFaceVisible(pupil))
            reason = Loc.GetString("wg-lesson-busy");
        else if (record != null && (record.Language.Id != language.Id || record.Learned))
            reason = Loc.GetString("wg-lesson-one-language", ("language", _prototypes.Index(record.Language).Name));
        else if (record != null && _timing.CurTime < record.NextLesson)
            reason = Loc.GetString("wg-lesson-too-soon", ("minutes", (int) Math.Ceiling((record.NextLesson - _timing.CurTime).TotalMinutes)));
        else if (rules.OnePupil && HasPupil(teacher))
            reason = Loc.GetString("wg-lesson-one-pupil");
        else if (!AreSeated(pupil, teacher, rules))
            reason = Loc.GetString("wg-lesson-not-seated");
        else if (!_interaction.InRangeUnobstructed(pupil, teacher, rules.Range))
            reason = Loc.GetString("wg-lesson-far", ("other", other));
        else if (!_blocker.CanInteract(pupil, teacher) || !_blocker.CanConsciouslyPerformAction(teacher) || !_blocker.CanSpeak(teacher))
            reason = Loc.GetString("wg-lesson-unable");

        return reason == null;
    }

    private bool HasPupil(EntityUid teacher)
    {
        var lessons = EntityQueryEnumerator<WGLessonComponent>();
        while (lessons.MoveNext(out var lesson))
        {
            if (lesson.Teacher == teacher)
                return true;
        }

        return false;
    }

    private bool AreSeated(EntityUid pupil, EntityUid teacher, WGLessonRules rules)
    {
        return !rules.Seated || _buckle.IsBuckled(pupil) && _buckle.IsBuckled(teacher);
    }

    private NetUserId? GetPlayer(EntityUid pupil)
    {
        return CompOrNull<ActorComponent>(pupil)?.PlayerSession.UserId;
    }

    /// <summary>What the player in this body has learned so far this round.</summary>
    public WGLessonRecord? GetRecord(EntityUid pupil)
    {
        return GetPlayer(pupil) is { } player ? _records.GetValueOrDefault(player) : null;
    }

    private void TryStartLesson(EntityUid pupil, EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        SetLesson(pupil, teacher, language, rules);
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

        var start = Loc.GetString(rules.Seated ? "wg-lesson-start-seated" : "wg-lesson-start");
        _popup.PopupEntity(start, pupil, pupil);
        _popup.PopupEntity(start, teacher, teacher);
    }

    private void SetLesson(EntityUid pupil, EntityUid teacher, ProtoId<LanguagePrototype> language, WGLessonRules rules)
    {
        var lesson = EnsureComp<WGLessonComponent>(pupil);
        lesson.Teacher = teacher;
        lesson.Language = language;
        lesson.Rules = rules;
        lesson.TeacherAt = Transform(teacher).Coordinates;
    }

    private void OnLessonAttempt(Entity<WGLessonComponent> ent, ref DoAfterAttemptEvent<WGLessonDoAfterEvent> args)
    {
        var teacher = ent.Comp.Teacher;
        if (!_transform.InRange(Transform(teacher).Coordinates, ent.Comp.TeacherAt, TeacherShift)
            || !_blocker.CanConsciouslyPerformAction(teacher) || !AreSeated(ent, teacher, ent.Comp.Rules))
            args.Cancel();
    }

    private void OnLessonEnded(Entity<WGLessonComponent> ent, ref WGLessonDoAfterEvent args)
    {
        var (teacher, language, rules) = (ent.Comp.Teacher, ent.Comp.Language, ent.Comp.Rules);
        RemComp<WGLessonComponent>(ent);

        if (args.Cancelled || GetPlayer(ent) is not { } player)
        {
            var stopped = Loc.GetString(rules.GoesOn ? "wg-lesson-paused" : "wg-lesson-stopped");
            _popup.PopupEntity(stopped, ent, ent);
            if (!TerminatingOrDeleted(teacher))
                _popup.PopupEntity(stopped, teacher, teacher);
            return;
        }

        if (!_records.TryGetValue(player, out var record))
            _records[player] = record = new WGLessonRecord { Language = language };

        // Counted as a share, so a lesson from one kind of teacher is worth no more with another.
        record.Lessons++;
        record.Progress += 1f / Math.Max(1, rules.Lessons);
        record.NextLesson = _timing.CurTime + rules.Spacing;
        record.Learned = record.Progress >= 1f - Tolerance;
        var done = Math.Min(rules.Lessons, (int) MathF.Floor(record.Progress * rules.Lessons + Tolerance));

        var name = _prototypes.Index(language).Name;
        if (record.Learned)
        {
            GiveLanguage(ent, language);
            _popup.PopupEntity(Loc.GetString("wg-lesson-learned", ("language", name)), ent, ent, PopupType.Medium);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString(rules.GoesOn ? "wg-lesson-done-going" : "wg-lesson-done",
                ("language", name), ("done", done), ("lessons", rules.Lessons), ("minutes", (int) rules.Spacing.TotalMinutes)), ent, ent);
        }

        _popup.PopupEntity(Loc.GetString("wg-lesson-done-teacher", ("done", done), ("lessons", rules.Lessons)), teacher, teacher);
        if (!rules.GoesOn || record.Learned)
            return;

        if (!CanStart(ent, ent, teacher, language, rules, out var reason))
        {
            _popup.PopupEntity(reason, ent, ent);
            return;
        }

        SetLesson(ent, teacher, language, rules);
        args.Repeat = true;
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (_records.TryGetValue(args.Player.UserId, out var record) && record.Learned)
            GiveLanguage(args.Entity, record.Language);
    }

    /// <summary>The next one in this body hasn't had the lessons.</summary>
    private void OnPlayerDetached(Entity<WGTaughtLanguageComponent> ent, ref PlayerDetachedEvent args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        RemComp<WGTaughtLanguageComponent>(ent);
        _language.UpdateEntityLanguages(ent.Owner);
    }

    private void OnDetermineLanguages(Entity<WGTaughtLanguageComponent> ent, ref DetermineEntityLanguagesEvent args)
    {
        args.UnderstoodLanguages.Add(ent.Comp.Language);
    }

    /// <summary>Lets a body understand the language on top of what it knows by itself, while its player stays.</summary>
    private void GiveLanguage(EntityUid body, ProtoId<LanguagePrototype> language)
    {
        if (!HasComp<LanguageSpeakerComponent>(body))
            return;

        EnsureComp<WGTaughtLanguageComponent>(body).Language = language;
        _language.UpdateEntityLanguages(body);
    }
}
