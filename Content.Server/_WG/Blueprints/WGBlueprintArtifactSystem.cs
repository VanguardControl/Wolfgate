using System.Linq;
using Content.Server.Popups;
using Content.Server.Research.Systems;
using Content.Shared._WG.Blueprints;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Blueprints;

/// <summary>On an artifact somebody has begun to unlock.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBlueprintArtifactComponent : Component
{
    /// <summary>Whether it was opened to the last node before, so it has given up what it had.</summary>
    [ViewVariables]
    public bool Spent;
}

/// <summary>
/// An artifact opened to its last node gives up a shard of a Lost technology the research server beside it lacks, a few times
/// a round, so a science crew without a pilot recovers something too.
/// </summary>
public sealed partial class WGBlueprintArtifactSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private SharedXenoArtifactSystem _artifacts = default!;
    [Dependency] private WGBlueprintSystem _blueprints = default!;

    /// <summary>The kind of technology whose shards artifacts hold: Lost.</summary>
    private const int ShardTier = 2;

    public override void Initialize()
    {
        base.Initialize();
        // Another system has the artifact's own event, so it is heard through a component of its own.
        SubscribeLocalEvent<XenoArtifactUnlockingComponent, ComponentStartup>(OnUnlocking);
        SubscribeLocalEvent<WGBlueprintArtifactComponent, ArtifactUnlockingFinishedEvent>(OnUnlocked);
    }

    private void OnUnlocking(Entity<XenoArtifactUnlockingComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<WGBlueprintArtifactComponent>(ent);
    }

    private void OnUnlocked(Entity<WGBlueprintArtifactComponent> ent, ref ArtifactUnlockingFinishedEvent args)
    {
        if (args.UnlockedNode != null)
            TryGiveShard(ent);
    }

    /// <summary>Gives up the artifact's shard if it is open to its last node and there is one to give.</summary>
    public EntityUid? TryGiveShard(Entity<WGBlueprintArtifactComponent> ent)
    {
        if (ent.Comp.Spent || !_research.WGHunting || !TryComp<XenoArtifactComponent>(ent, out var artifact)
            || _artifacts.GetAllNodes((ent, artifact)).Any(node => node.Comp.Locked)
            || Transform(ent).GridUid is not { } grid)
            return null;

        ent.Comp.Spent = true;
        var aboard = EnsureComp<WGBlueprintGridComponent>(grid);
        if (aboard.ArtifactShards >= _cfg.GetCVar(WGBlueprintCVars.ArtifactShards) || ServerOn(grid) is not { } server)
            return null;

        // One the server is ready for if there is any, else one it still lacks something for: a Construct works without.
        var ready = new List<WGBlueprintPatternPrototype>();
        var early = new List<WGBlueprintPatternPrototype>();
        foreach (var pattern in _proto.EnumeratePrototypes<WGBlueprintPatternPrototype>())
        {
            if (pattern.Technology == null || pattern.Tier != ShardTier || aboard.ArtifactPatterns.Contains(pattern.ID)
                || !_blueprints.Fits(server, pattern) || _blueprints.IsOwned(server, pattern))
                continue;

            (_blueprints.PrerequisitesKnown(server, pattern) ? ready : early).Add(pattern);
        }

        var pool = ready.Count > 0 ? ready : early;
        if (pool.Count == 0)
            return null;

        aboard.ArtifactShards++;
        var picked = _random.Pick(pool);
        aboard.ArtifactPatterns.Add(picked.ID);
        var shard = _blueprints.SpawnFor(WGBlueprintSystem.ShardProto, picked, Transform(ent).Coordinates, "wg-blueprint-shard-name");
        _popup.PopupEntity(Loc.GetString("wg-blueprint-artifact-shard"), ent, PopupType.Medium);
        return shard;
    }

    private EntityUid? ServerOn(EntityUid grid)
    {
        var query = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return uid;
        }

        return null;
    }
}
