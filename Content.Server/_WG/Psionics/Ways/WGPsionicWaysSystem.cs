using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared.Body.Events;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.XAE;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Ways;

/// <summary>
/// The ways in that need no storyteller: the Still Mind trait, the quiescent lobe and the relic. Each leaves someone a
/// latent, and none works on a synthetic, on a body with powered implants, or on someone who is a psion already.
/// </summary>
public sealed partial class WGPsionicWaysSystem : EntitySystem
{
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStillMindComponent, MapInitEvent>(OnStillMindInit);
        SubscribeLocalEvent<WGStillMindComponent, WGPsionRememberedEvent>(OnStillMindRemembered);
        SubscribeLocalEvent<WGPsionicLobeComponent, OrganAddedToBodyEvent>(OnLobeAdded);
    }

    /// <summary>Whether a way in can take hold of this body: alive, organic, unaugmented and not a psion yet.</summary>
    public bool CanWake(EntityUid uid)
    {
        return !_psionics.IsPsion(uid)
               && _bodies.IsLivingMind(uid)
               && !_bodies.IsMachine(uid)
               && !_bodies.HasChrome(uid);
    }

    /// <summary>Makes someone a latent, if a way in can take hold of them, and tells them. Quietly false otherwise.</summary>
    public bool TryWake(EntityUid uid, string way, bool tell = true)
    {
        if (!CanWake(uid))
            return false;

        _psionics.MakePsion(uid);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(uid):player} woke as a latent psion through {way}");
        if (tell)
            Tell(uid);

        return true;
    }

    /// <summary>The one line a new latent is given.</summary>
    private bool Tell(EntityUid uid)
    {
        return _chat.Private(uid, Loc.GetString("wg-psionics-ways-woken"));
    }

    private void OnStillMindInit(Entity<WGStillMindComponent> ent, ref MapInitEvent args)
    {
        // The line waits for a player and for their saved record, which may say they were a psion already.
        ent.Comp.Owed = TryWake(ent, "the Still Mind trait", false);
    }

    /// <summary>A saved record made them what they already were, so there is nothing new to tell.</summary>
    private void OnStillMindRemembered(Entity<WGStillMindComponent> ent, ref WGPsionRememberedEvent args)
    {
        ent.Comp.Owed = false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGStillMindComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var still, out _))
        {
            if (!still.Owed || TryComp<WGPsionicCharacterComponent>(uid, out var character) && character.Reading)
                continue;

            still.Owed = false;
            if (_psionics.IsPsion(uid))
                Tell(uid);
        }
    }

    private void OnLobeAdded(Entity<WGPsionicLobeComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (ent.Comp.Spent || !TryWake(args.Body, $"the quiescent lobe {ToPrettyString(ent)}"))
            return;

        Spend(ent);
    }

    /// <summary>Uses a lobe up: it wakes nobody else, and looks it.</summary>
    public void Spend(Entity<WGPsionicLobeComponent> ent)
    {
        ent.Comp.Spent = true;
        _meta.SetEntityName(ent, Loc.GetString(ent.Comp.SpentName));
        _meta.SetEntityDescription(ent, Loc.GetString(ent.Comp.SpentDescription));
        _appearance.SetData(ent, WGPsionicLobeVisuals.Spent, true);
    }
}

/// <summary>The relic's effect: the capstone silence round the artifact, and a chance to leave each minded person near it latent.</summary>
public sealed partial class WGXAEStillnessSystem : BaseXAESystem<WGXAEStillnessComponent>
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicWaysSystem _ways = default!;

    private const float TellSeconds = 1f;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    protected override void OnActivated(Entity<WGXAEStillnessComponent> ent, ref XenoArtifactNodeActivatedEvent args)
    {
        Wake(_transform.GetMapCoordinates(args.Artifact), ent.Comp.Range, ent.Comp.Chance);
    }

    /// <summary>The relic waking: everyone near hears it, and each minded person in range may be left latent.</summary>
    public int Wake(MapCoordinates at, float range, float chance)
    {
        if (at.MapId == MapId.Nullspace)
            return 0;

        _psionics.Tell(at, _cfg.GetCVar(WGPsionicsCVars.TellCapstoneRadius), TellSeconds, WGPsionics.FleetBlue, WGPsionicTellKind.Capstone);
        _mobs.Clear();
        _lookup.GetEntitiesInRange(at, range, _mobs);
        var woken = 0;
        foreach (var mob in _mobs)
        {
            if (!_mind.TryGetMind(mob, out _, out _) || !_random.Prob(Math.Clamp(chance, 0f, 1f)))
                continue;

            if (_ways.TryWake(mob, "a relic"))
                woken++;
        }

        return woken;
    }
}
