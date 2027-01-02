using System.Linq;
using Content.Server._DV.Mail.Components;
using Content.Server._DV.Mail.EntitySystems;
using Content.Server._NF.Mail.Components;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Tag;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>Somebody who got away from the Shard gets a letter in the post later, with a cup: their bed is made up.</summary>
public sealed partial class WGCathedralLetterSystem : EntitySystem
{
    private static readonly EntProtoId Parcel = "WGMailCathedralLetter";
    private static readonly ProtoId<TagPrototype> Mail = "Mail";

    /// <summary>Minutes after the Shard has gone at which it comes, how often it is tried again, and how long before nobody writes any more.</summary>
    private const float Soonest = 6f, Latest = 12f;
    private static readonly TimeSpan Again = TimeSpan.FromSeconds(30), GivesUp = TimeSpan.FromMinutes(20);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MailSystem _mail = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SectorServiceSystem _sector = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    /// <summary>Who has left it alive since it last rose, and the name that was kept for them.</summary>
    private readonly Dictionary<NetUserId, string> _left = new();
    private (NetUserId To, string Name, TimeSpan Until)? _letter;
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralLeftEvent>(OnLeft);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _left.Clear();
            _letter = null;
        });
    }

    private void OnLeft(ref WGCathedralLeftEvent args)
    {
        if (_players.TryGetSessionById(args.User, out var session) && session.AttachedEntity is { } mob && _mobs.IsAlive(mob) && !_world.Belongs(mob)
            && !_world.OnWorld(Transform(mob).MapUid) && !HasComp<WGNamelessComponent>(mob) && TryComp<WGPlaceKeptComponent>(mob, out var place))
            _left[args.User] = place.Name;
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Tolling)
            _left.Clear();
        else if (args.World.Comp.Phase == WGCathedralPhase.Under && args.From == WGCathedralPhase.Sinking)
            Write();
    }

    /// <summary>Has one of those who left written to. Whether there was anybody.</summary>
    public bool Write()
    {
        if (_left.Count == 0)
            return false;

        var (user, name) = _random.Pick(_left);
        _left.Clear();
        _next = _timing.CurTime + TimeSpan.FromMinutes(_random.NextFloat(Soonest, Latest));
        _letter = (user, name, _next + GivesUp);
        return true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_letter is not { } letter || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Again;
        if (_timing.CurTime > letter.Until || Send(letter.To, letter.Name) != null)
            _letter = null;
    }

    /// <summary>Puts the letter where the mail comes in, addressed as all of it is. Null if there is nowhere, or nobody to have it.</summary>
    public EntityUid? Send(NetUserId to, string name)
    {
        if (!_players.TryGetSessionById(to, out var session) || session.AttachedEntity is not { } mob || !_mobs.IsAlive(mob)
            || !_mail.TryGetMailRecipientForReceiver(mob, out var recipient) || !TryComp<SectorMailComponent>(_sector.GetServiceEntity(), out var sector))
            return null;

        var offices = new List<Entity<MailTeleporterComponent>>();
        var all = EntityQueryEnumerator<MailTeleporterComponent>();
        while (all.MoveNext(out var uid, out var office))
        {
            if (_power.IsPowered(uid))
                offices.Add((uid, office));
        }

        if (offices.Count == 0)
            return null;

        var at = _random.Pick(offices);
        var parcel = SpawnAttachedTo(Parcel, Transform(at).Coordinates);
        _mail.SetupMail(parcel, sector, recipient.Value);
        _tags.AddTag(parcel, Mail);
        if (_containers.TryGetContainer(parcel, "contents", out var contents))
        {
            foreach (var letter in contents.ContainedEntities)
            {
                if (TryComp<PaperComponent>(letter, out var paper))
                    _paper.SetContent((letter, paper), Loc.GetString("wg-cathedral-letter", ("name", FormattedMessage.EscapeText(name))));
            }
        }

        _audio.PlayPvs(at.Comp.TeleportSound, at);
        return parcel;
    }
}
