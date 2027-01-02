using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared.Body.Events;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.XAE;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Ways;

/// <summary>
/// The ways in that need no storyteller: the Still Mind trait, the quiescent lobe and the relic. Each leaves someone a
/// latent, and none works on a synthetic or on someone who is a psion already. The first two are chosen, so they work on
/// a body with augments, which go dormant; the relic, which nobody asked, passes it by. A side server wouldn't keep it, so
/// there the lobe and the relic wake nobody.
/// </summary>
public sealed partial class WGPsionicWaysSystem : EntitySystem
{
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>The lobe, and its place in the head.</summary>
    private static readonly EntProtoId Lobe = "WGOrganPsionicLobe";
    private const string LobeSlot = "psionic_lobe";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStillMindComponent, MapInitEvent>(OnStillMindInit);
        SubscribeLocalEvent<WGStillMindComponent, WGPsionAwakenedEvent>(OnStillMindAwakened);
        SubscribeLocalEvent<WGStillMindComponent, WGPsionRememberedEvent>(OnStillMindRemembered);
        SubscribeLocalEvent<WGPsionicLobeComponent, OrganAddedToBodyEvent>(OnLobeAdded);
    }

    /// <summary>Whether a way in can take hold of this body: alive, organic and not a psion yet.</summary>
    public bool CanWake(EntityUid uid)
    {
        return !_psionics.IsPsion(uid) && _bodies.IsLivingMind(uid) && !_bodies.IsMachine(uid);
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
        if (TryComp<WGPsionComponent>(ent, out var psion) && psion.Rank >= WGPsionicRanks.PrimaryRank)
            GrowLobe(ent);
    }

    private void OnStillMindAwakened(Entity<WGStillMindComponent> ent, ref WGPsionAwakenedEvent args)
    {
        GrowLobe(ent);
    }

    /// <summary>
    /// Grows a lobe in somebody's head, where a surgeon would have set one. It is their own waking, so it is spent and wakes
    /// nobody else. False for somebody who has one, or no head for it.
    /// </summary>
    public bool GrowLobe(EntityUid uid)
    {
        if (_body.GetBodyChildrenOfType(uid, BodyPartType.Head).FirstOrDefault() is not { Id.Valid: true } head
            || _body.GetBodyOrgans(uid).Any(organ => HasComp<WGPsionicLobeComponent>(organ.Id))
            || !_body.TryCreateOrganSlot(head.Id, LobeSlot, out _, head.Component))
            return false;

        // Making the slot doesn't, and clients would lose what is in it.
        Dirty(head.Id, head.Component);
        var lobe = SpawnAttachedTo(Lobe, Transform(uid).Coordinates);
        Spend((lobe, Comp<WGPsionicLobeComponent>(lobe)));
        if (_body.InsertOrgan(head.Id, lobe, LobeSlot, head.Component))
            return true;

        Del(lobe);
        return false;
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
        if (ent.Comp.Spent || _side.IsSide || !TryWake(args.Body, $"the quiescent lobe {ToPrettyString(ent)}"))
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
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGSideServerManager _side = default!;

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

        _psionics.Tell(at, _cfg.GetCVar(WGPsionicsCVars.TellCapstoneRadius), TellSeconds, WGPsionics.FieldBlue, WGPsionicTellKind.Capstone);
        if (_side.IsSide)
            return 0;

        _mobs.Clear();
        _lookup.GetEntitiesInRange(at, range, _mobs);
        var woken = 0;
        foreach (var mob in _mobs)
        {
            // Nobody loses the use of their augments to a relic somebody else set off.
            if (!_mind.TryGetMind(mob, out _, out _) || _bodies.HasChrome(mob) || !_random.Prob(Math.Clamp(chance, 0f, 1f)))
                continue;

            if (_ways.TryWake(mob, "a relic"))
                woken++;
        }

        return woken;
    }
}
