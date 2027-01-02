using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared.Station.Components;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.World;

/// <summary>Warns the sector: bells before a rising, a few words each time, and the time left for whoever is on the Shard.</summary>
public sealed partial class WGCathedralWarningSystem : EntitySystem
{
    private static readonly Color Notice = Color.FromHex("#C9A15A");
    private static readonly SoundSpecifier Bell = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/toll.ogg");

    /// <summary>Under the words, and as it comes: the sound the Monolith makes when it sees. This is a piece of it.</summary>
    private static readonly SoundSpecifier Sees = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/notice.ogg");
    private static readonly SoundSpecifier Arrives = new SoundPathSpecifier(WGCathedralSounds.Arrives);
    private static readonly SoundSpecifier Leaves = new SoundPathSpecifier(WGCathedralSounds.Leaves);
    private static readonly SoundSpecifier Knell = new SoundPathSpecifier(WGCathedralSounds.Knell);

    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _worlds = default!;

    /// <summary>The sinking whose last breath has been told already.</summary>
    private TimeSpan _knelled;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralBellEvent>(OnBell);
        SubscribeLocalEvent<WGCathedralStillEvent>(OnStill);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_worlds.TryGetWorld(out var world) || world.Value.Comp is not { Phase: WGCathedralPhase.Sinking } comp
            || _knelled == comp.Sinks || _timing.CurTime < comp.Sinks - TimeSpan.FromSeconds(WGCathedralBreath.Length))
            return;

        // The last breath: on the world itself the bell is struck on every beat until it goes.
        _knelled = comp.Sinks;
        _audio.PlayGlobal(Knell, Visitors(), true);
        Show(Loc.GetString("wg-cathedral-world-knell"));
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        var world = args.World.Comp;
        switch (world.Phase)
        {
            case WGCathedralPhase.Tolling:
                Tell("wg-cathedral-world-coming", Sees);
                break;
            case WGCathedralPhase.Up:
                Tell("wg-cathedral-world-up", null);
                _audio.PlayGlobal(Arrives, Everyone(), true, AudioParams.Default.WithVolume(-1f));
                break;
            case WGCathedralPhase.Sinking:
                Tell("wg-cathedral-world-sinks", Sees);
                // Only those who would go with it are told when.
                var left = Loc.GetString("wg-cathedral-world-left", ("minutes", Minutes(world.Sinks - _timing.CurTime)));
                Say(Visitors(), left);
                Show(left);
                break;
            case WGCathedralPhase.Under when args.From == WGCathedralPhase.Tolling:
                Tell("wg-cathedral-world-skipped", Sees);
                break;
            case WGCathedralPhase.Under:
                _audio.PlayGlobal(Leaves, Everyone(), true, AudioParams.Default.WithVolume(-6f));
                Show(Loc.GetString("wg-cathedral-world-gone"));
                break;
        }
    }

    /// <summary>The last of its chapels is lost, and nothing is sung there any more.</summary>
    private void OnStill(ref WGCathedralStillEvent args)
    {
        if (args.Still && _worlds.TryGetWorld(out var world) && world.Value.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking)
            Tell("wg-cathedral-world-quiet", Sees);
    }

    private void OnBell(ref WGCathedralBellEvent args)
    {
        var everyone = Everyone();
        _audio.PlayGlobal(Bell, everyone, true, AudioParams.Default.WithVolume(-3f));
        RaiseNetworkEvent(new WGCathedralTollEvent(), everyone);
        if (args.World.Comp.Spot is { } spot)
            TurnPets(args.World.Comp.Sector, spot, args.Bell);
    }

    /// <summary>Turns each station's pets toward the place, a quarter of the way a bell. A pet is any pettable creature that nobody plays.</summary>
    private void TurnPets(EntityUid sector, Vector2 spot, int bell)
    {
        var left = Math.Max(1, 5 - bell);
        var pets = EntityQueryEnumerator<InteractionPopupComponent, TransformComponent>();
        while (pets.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != sector || !HasComp<StationMemberComponent>(xform.GridUid) || HasComp<ActorComponent>(uid)
                || HasComp<HumanoidAppearanceComponent>(uid) || !_mobs.IsAlive(uid))
                continue;

            var toward = (spot - _transform.GetWorldPosition(xform)).ToWorldAngle();
            var facing = _transform.GetWorldRotation(xform);
            _transform.SetWorldRotation(uid, facing + Angle.ShortestDistance(facing, toward) / left);
        }
    }

    /// <summary>A few words to everyone, wherever they are, as with the bell: nobody sends them, so no transceiver carries them.</summary>
    private void Tell(string key, SoundSpecifier? sound)
    {
        var everyone = Everyone();
        Say(everyone, Loc.GetString(key));
        if (sound != null)
            _audio.PlayGlobal(sound, everyone, true, AudioParams.Default.WithVolume(-2f));
    }

    /// <summary>Puts a line in chat in its own letters, with no heading over it.</summary>
    private void Say(Filter to, string text)
    {
        var line = Loc.GetString("wg-cathedral-world-line", ("text", FormattedMessage.EscapeText(text)));
        _chat.ChatMessageToManyFiltered(to, ChatChannel.Radio, text, line, default, false, true, Notice);
        _log.Add(LogType.Chat, LogImpact.Low, $"The Shard, to {to.Count} players: {text}");
    }

    /// <summary>Shows everyone on the world a line over their own head, wherever on it they are.</summary>
    private void Show(string text)
    {
        foreach (var (_, mob, _) in _worlds.Present())
        {
            _worlds.Show(mob, text, PopupType.LargeCaution);
        }
    }

    private Filter Visitors()
    {
        return Filter.Empty().AddPlayers(_worlds.Present().Select(visitor => visitor.Session));
    }

    private Filter Everyone()
    {
        return Filter.Empty().AddWhere(_ticker.UserHasJoinedGame);
    }

    private static int Minutes(TimeSpan time)
    {
        return Math.Max(1, (int) Math.Round(time.TotalMinutes));
    }
}
