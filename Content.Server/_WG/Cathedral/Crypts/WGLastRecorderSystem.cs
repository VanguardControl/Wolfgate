using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Memory;
using Content.Server.Chat.Systems;
using Content.Server.Decals;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Crypts;

/// <summary>The one blank recorder in the crypts. It keeps the last things said near it and before the altar above.</summary>
public sealed partial class WGLastRecorderSystem : EntitySystem
{
    /// <summary>Lines it keeps.</summary>
    public const int Keeps = 5;

    /// <summary>Tiles from it, and from the crossing over it, at which it hears somebody.</summary>
    private const float Below = 5.5f, Above = 9f;

    private static readonly EntProtoId Recorder = "WGCryptLastRecorder";
    private static readonly string[] Burns = { "burnt1", "burnt2", "burnt3", "burnt4" };
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(3);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;

    private readonly List<(string Who, string Line)> _heard = new();
    private Entity<WGCathedralLandComponent>? _ground;

    /// <summary>The last thing that was said there this round; null if nothing has been.</summary>
    public (string Who, string Line)? Newest => _heard.Count > 0 ? _heard[^1] : null;

    /// <summary>What is on it, the oldest first.</summary>
    public IReadOnlyList<(string Who, string Line)> Heard => _heard;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGLastRecorderComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _heard.Clear();
            _ground = null;
        });
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        _heard.Clear();
        _ground = args.Ground;
        if (args.Ground.Comp is not { Below: { } below, Plan: { } plan } land)
            return;

        var middle = land.Origin + plan.RoundRoom + new Vector2(0.5f, 0.5f);
        SpawnAtPosition(Recorder, new EntityCoordinates(below, middle));

        // Something burned the floor once, and the passages follow the rays.
        foreach (var chapel in plan.Chapels)
        {
            var ray = Vector2.Normalize(chapel.Centre - plan.RoundRoom);
            for (var i = 0; i < 4; i++)
            {
                var at = middle + ray * (1.1f + 0.9f * i) - new Vector2(0.5f, 0.5f);
                _decals.TryAddDecal(Burns[(chapel.Road + i) % Burns.Length], new EntityCoordinates(below, at), out _, Color.Black.WithAlpha(0.85f - 0.15f * i), ray.ToWorldAngle());
            }
        }
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !HasComp<ActorComponent>(args.Source) || string.IsNullOrWhiteSpace(args.Message) || !args.InCommon() || !Hears(args.Source))
            return;

        var line = args.Message.Length > WGCathedralSystem.Longest ? args.Message[..WGCathedralSystem.Longest] : args.Message;
        _heard.Add((Identity.Name(args.Source, EntityManager), line));
        if (_heard.Count > Keeps)
            _heard.RemoveAt(0);
    }

    /// <summary>Takes off it whatever somebody said, the line from last round too.</summary>
    public void Forget(string name)
    {
        _heard.RemoveAll(said => string.Equals(said.Who, name, StringComparison.OrdinalIgnoreCase));
        if (_memory.Last is { Said: { } last } memory && string.Equals(last.Who, name, StringComparison.OrdinalIgnoreCase))
            memory.Said = null;
        _memory.ForgetWords(name);
    }

    private bool Hears(EntityUid mob)
    {
        if (_ground is not { } ground || TerminatingOrDeleted(ground) || ground.Comp.Plan is not { } plan)
            return false;

        var map = Transform(mob).MapUid;
        if (map != ground.Owner && map != ground.Comp.Below)
            return false;

        var off = _transform.GetWorldPosition(mob) - (ground.Comp.Origin + plan.RoundRoom + new Vector2(0.5f, 0.5f));
        return off.Length() <= (map == ground.Owner ? Above : Below);
    }

    private void OnTouched(Entity<WGLastRecorderComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Says.Count > 0)
            return;

        foreach (var line in _heard)
        {
            ent.Comp.Says.Enqueue(line);
        }

        // Nobody has been here yet tonight. Somebody was, last time.
        if (_heard.Count == 0 && _memory.Last?.Said is { } said)
            ent.Comp.Says.Enqueue(said);
        ent.Comp.Next = _timing.CurTime + TimeSpan.FromSeconds(1);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var all = EntityQueryEnumerator<WGLastRecorderComponent>();
        while (all.MoveNext(out var uid, out var comp))
        {
            if (comp.Says.Count == 0 || now < comp.Next)
                continue;

            comp.Next = now + Between;
            var (who, line) = comp.Says.Dequeue();
            _chat.TrySendInGameICMessage(uid, line, InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit, nameOverride: who, checkRadioPrefix: false, ignoreActionBlocker: true);
        }
    }
}
