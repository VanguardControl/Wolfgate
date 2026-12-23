using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._Impstation.Thaven;
using Content.Server.Administration.Logs;
using Content.Shared._Impstation.Thaven;
using Content.Shared._WG.RaceThaven.Cairn;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceThaven.Cairn;

/// <summary>
/// A cairn a Thaven sits with for a minute, to let one rolled Mood go and take whatever comes in its place, or to note that
/// they kept their code. The wait afterwards belongs to the player, so another cairn or another body is no way round it.
/// </summary>
public sealed partial class WGCairnSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private ThavenMoodsSystem _moods = default!;
    [Dependency] private WGThavenBodySystem _body = default!;

    private static readonly ProtoId<TagPrototype> RockTag = "RockMaterial";
    private static readonly VerbCategory LetGoCategory = new("wg-thaven-cairn-verb-let-go", null);

    private static readonly SpriteSpecifier NoteIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/scroll.svg.192dpi.png"));

    /// <summary>When each player can sit again.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _again = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGCairnComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGCairnComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCairnComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGCairnComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCairnKeeperComponent, WGCairnSitDoAfterEvent>(OnSat);
        SubscribeLocalEvent<WGCairnKeeperComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _again.Clear();
    }

    private void OnRejuvenate(Entity<WGCairnKeeperComponent> ent, ref RejuvenateEvent args)
    {
        if (TryComp<ActorComponent>(ent, out var actor))
            _again.Remove(actor.PlayerSession.UserId);
    }

    #region The stones

    private void OnStartup(Entity<WGCairnComponent> ent, ref ComponentStartup args)
    {
        UpdateHeight(ent);
    }

    /// <summary>Names the one who built it. Their rocks are the ones at the bottom.</summary>
    public void SetBuilder(EntityUid uid, EntityUid builder)
    {
        if (!TryComp<WGCairnComponent>(uid, out var cairn))
            return;

        cairn.Builder = Identity.Name(builder, EntityManager);
        cairn.People.Add(_body.PersonOf(builder));
    }

    private void OnInteractUsing(Entity<WGCairnComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tags.HasTag(args.Used, RockTag) || !HasComp<WGCairnKeeperComponent>(args.User))
            return;

        args.Handled = true;
        TryAddStone(ent, args.User, args.Used);
    }

    /// <summary>Lays a rock on top, one for each Thaven.</summary>
    public bool TryAddStone(Entity<WGCairnComponent> ent, EntityUid user, EntityUid rock)
    {
        if (!_body.CanAct(user))
            return false;

        var person = _body.PersonOf(user);
        if (ent.Comp.People.Contains(person))
        {
            _body.Tell(user, "wg-thaven-cairn-already");
            return false;
        }

        if (ent.Comp.BaseStones + ent.Comp.Added.Count >= ent.Comp.MaxStones)
        {
            _body.Tell(user, "wg-thaven-cairn-full");
            return false;
        }

        ent.Comp.People.Add(person);
        ent.Comp.Added.Add(Identity.Name(user, EntityManager));
        UpdateHeight(ent);
        QueueDel(rock);
        _popup.PopupEntity(Loc.GetString("wg-thaven-cairn-added", ("user", Identity.Entity(user, EntityManager))), ent);
        return true;
    }

    private void UpdateHeight(Entity<WGCairnComponent> ent)
    {
        var stones = ent.Comp.BaseStones + ent.Comp.Added.Count;
        var height = stones >= ent.Comp.MaxStones ? WGCairnHeight.High
            : stones >= ent.Comp.MiddleStones ? WGCairnHeight.Middle
            : WGCairnHeight.Low;
        _appearance.SetData(ent, WGCairnVisuals.Height, height);
    }

    private void OnExamined(Entity<WGCairnComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Builder.Length == 0)
            return;

        using (args.PushGroup(nameof(WGCairnComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-thaven-cairn-examine", ("builder", FormattedMessage.EscapeText(ent.Comp.Builder))), 1);
            if (ent.Comp.Added.Count > 0)
            {
                args.PushMarkup(Loc.GetString("wg-thaven-cairn-examine-added",
                    ("names", FormattedMessage.EscapeText(string.Join(", ", ent.Comp.Added)))));
            }
        }
    }

    #endregion

    #region Sitting

    private void OnGetVerbs(Entity<WGCairnComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp<WGCairnKeeperComponent>(args.User, out var keeper))
            return;

        var user = args.User;
        foreach (var mood in _moods.GetMoods(user, ThavenMoodSource.Rolled))
        {
            var id = mood.Id;
            args.Verbs.Add(new Verb
            {
                Category = LetGoCategory,
                Text = mood.GetLocName(),
                Message = Loc.GetString("wg-thaven-cairn-verb-let-go-message"),
                Act = () => TrySit(ent, (user, keeper), id),
            });
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-thaven-cairn-verb-note"),
            Message = Loc.GetString("wg-thaven-cairn-verb-note-message"),
            Icon = NoteIcon,
            Act = () => TrySit(ent, (user, keeper), 0),
        });
    }

    /// <summary>Sits a Thaven down with a cairn, to let this rolled Mood go, or with 0 to change nothing.</summary>
    public bool TrySit(Entity<WGCairnComponent> cairn, Entity<WGCairnKeeperComponent> user, int moodId)
    {
        if (!CanSit(user, moodId, out _) || !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, user.Comp.SitTime,
                new WGCairnSitDoAfterEvent { MoodId = moodId }, user, cairn)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                MultiplyDelay = false,
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-thaven-cairn-sit", ("user", Identity.Entity(user, EntityManager))), user);
        return true;
    }

    private bool CanSit(Entity<WGCairnKeeperComponent> user, int moodId, [NotNullWhen(true)] out ICommonSession? player)
    {
        player = null;
        if (!TryComp<ActorComponent>(user, out var actor) || !_body.CanAct(user))
            return false;

        player = actor.PlayerSession;
        if (_again.TryGetValue(player.UserId, out var again) && _timing.CurTime < again)
        {
            _body.Tell(user, "wg-thaven-cairn-wait", ("minutes", (int) Math.Ceiling((again - _timing.CurTime).TotalMinutes)));
            return false;
        }

        // Only a rolled Mood goes. What was chosen, shared, sworn or forced stays.
        return moodId == 0 || _moods.GetMoods(user.Owner, ThavenMoodSource.Rolled).Any(mood => mood.Id == moodId);
    }

    private void OnSat(Entity<WGCairnKeeperComponent> ent, ref WGCairnSitDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !CanSit(ent, args.MoodId, out var player))
            return;

        args.Handled = true;
        if (args.MoodId != 0 && !_moods.TrySwapRolled(ent.Owner, args.MoodId))
        {
            _body.Tell(ent, "wg-thaven-cairn-nothing");
            return;
        }

        _again[player.UserId] = _timing.CurTime + ent.Comp.Wait;
        _body.Tell(ent, args.MoodId == 0 ? "wg-thaven-cairn-noted" : "wg-thaven-cairn-swapped");
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent):player} sat with a cairn and {(args.MoodId == 0 ? "kept their Moods" : "swapped a Mood")}");
    }

    #endregion
}
