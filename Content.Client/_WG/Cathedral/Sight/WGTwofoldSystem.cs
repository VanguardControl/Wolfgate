using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Laws;
using Content.Client._WG.Cathedral.People;
using Content.Client._WG.Cathedral.Strange;
using Content.Client.IconSmoothing;
using Content.Client.Inventory;
using Content.Shared._WG.BitmaskWalls;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Tag;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Swaps entities between their plain and sung sprites. Bodies and blood stay plain, and visitors are hidden from shut eyes.</summary>
public sealed partial class WGTwofoldSystem : EntitySystem
{
    public const string Look = "WGCathedralSung";

    /// <summary>Seconds a thing takes to turn, and between two looks at what has come into view.</summary>
    private const float Turns = 0.6f, Every = 0.25f;

    /// <summary>Seconds after somebody was put back within which all that they see there has come to them.</summary>
    public const float Comes = 0.3f;

    private static readonly ProtoId<TagPrototype> RobeTag = "WGCathedralRobe", HoodTag = "WGCathedralHood";
    private static readonly string[] Covered = { "outerClothing", "head" };

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPointLightSystem _pointLights = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGShardLightSystem _lights = default!;

    private readonly Dictionary<EntityUid, Turned> _turned = new();
    private readonly List<EntityUid> _done = new();

    /// <summary>Lights that somebody has with them who can't be seen.</summary>
    private readonly HashSet<EntityUid> _dark = new();
    private TimeSpan _next, _carried;
    private bool _here;

    private enum How : byte
    {
        /// <summary>Something else stands in its place.</summary>
        Swaps,

        /// <summary>It isn't there.</summary>
        Goes,

        /// <summary>The body stays, in other clothes.</summary>
        Dresses,

        /// <summary>It stays, and there is somebody with it.</summary>
        Joins,
    }

    /// <summary>One thing that has turned, or is turning.</summary>
    private sealed class Turned
    {
        public How How;
        public float At, Goal;

        /// <summary>How solid each layer was that it had.</summary>
        public float[] Own = Array.Empty<float>();

        /// <summary>How many layers the song has put on it.</summary>
        public int Added;

        public float Alpha = 1f;

        /// <summary>The song has made it invisible.</summary>
        public bool Hidden;

        /// <summary>Its light's colour as it is sung.</summary>
        public Color? Light;

        /// <summary>Those of the added layers that join their neighbours, with the start of their state, and how they were joined last.</summary>
        public List<(int Layer, string State)>? Stars;
        public string Joins = string.Empty;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGLongRoadSightSystem));
    }

    /// <summary>The Long Road has put somebody back: what they see there has turned already.</summary>
    public void Carry()
    {
        _carried = _timing.RealTime + TimeSpan.FromSeconds(Comes);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!_maps.TryGetMap(_eyes.CurrentEye.Position.MapId, out var map) || !HasComp<WGCathedralLayerComponent>(map))
        {
            if (_here)
                Leave();
            return;
        }

        _here = true;
        var now = _timing.RealTime;
        var carried = now < _carried;
        if ((now >= _next || carried) && (_sight.Amount > 0f || _turned.Count > 0 || _dark.Count > 0))
        {
            _next = now + TimeSpan.FromSeconds(Every);
            LookAround(map.Value);
        }

        var step = carried ? 1f : frameTime / (_sight.Shut is > 0f and < 1f ? 0.15f : Turns);
        foreach (var (uid, turned) in _turned)
        {
            if (turned.At == turned.Goal)
                continue;

            if (!TryComp<SpriteComponent>(uid, out var sprite))
            {
                _done.Add(uid);
                continue;
            }

            turned.At += Math.Clamp(turned.Goal - turned.At, -step, step);
            Draw((uid, sprite), turned);
            if (turned.At <= 0f)
            {
                Restore((uid, sprite), turned);
                _done.Add(uid);
            }
        }

        foreach (var uid in _done)
        {
            _turned.Remove(uid);
        }

        _done.Clear();
    }

    /// <summary>How far something has turned into what it is in the song, 0 to 1.</summary>
    public float TurnedBy(EntityUid uid) => _turned.TryGetValue(uid, out var turned) ? turned.At : 0f;

    /// <summary>Works out for everything in sight which of the two it should be.</summary>
    private void LookAround(EntityUid map)
    {
        foreach (var (uid, turned) in _turned)
        {
            if (TerminatingOrDeleted(uid))
                _done.Add(uid);
            // Whatever isn't asked for again below goes back to what it is.
            turned.Goal = 0f;
        }

        var amount = _sight.Amount;
        var things = EntityQueryEnumerator<WGTwofoldComponent, SpriteComponent>();
        while (things.MoveNext(out var uid, out var twofold, out var sprite))
        {
            if (Sees(uid, amount))
                Turn((uid, sprite), twofold.Sung.Count == 0 ? How.Goes : twofold.Beside ? How.Joins : How.Swaps, twofold);
        }

        var spilt = EntityQueryEnumerator<PuddleComponent, SpriteComponent, TransformComponent>();
        while (spilt.MoveNext(out var uid, out _, out var sprite, out var xform))
        {
            if (xform.MapUid == map && Sees(uid, amount))
                Turn((uid, sprite), How.Goes);
        }

        var people = EntityQueryEnumerator<MobStateComponent, SpriteComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out var mob, out var sprite, out var xform))
        {
            if (xform.MapUid != map || HasComp<WGTwofoldComponent>(uid))
                continue;

            var robed = HasComp<WGPilgrimComponent>(uid) || IsRobed(uid);
            if (mob.CurrentState == MobState.Dead)
            {
                if (Sees(uid, amount))
                    Turn((uid, sprite), How.Goes);
            }
            else if (HasComp<WGFolkComponent>(uid))
            {
                // WGFolkSystem has them in the song.
            }
            else if (!robed)
            {
                if (_sight.Shut > 0.5f)
                    Turn((uid, sprite), How.Goes);
            }
            else if (Sees(uid, amount))
            {
                Turn((uid, sprite), How.Dresses);
            }
        }

        if (_sight.Shut > 0.5f)
            Darken();
        else
            Lighten();
    }

    /// <summary>Whoever can't be seen gives no light either, and nothing that they have with them does.</summary>
    private void Darken()
    {
        var lights = EntityQueryEnumerator<PointLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var light, out var xform))
        {
            if (light.ContainerOccluded || !light.Enabled || !IsWithUnseen(uid, xform))
                continue;

            _pointLights.SetContainerOccluded(uid, true, light);
            _dark.Add(uid);
        }
    }

    private bool IsWithUnseen(EntityUid uid, TransformComponent xform)
    {
        for (var at = uid; at.IsValid(); at = xform.ParentUid, xform = at.IsValid() ? Transform(at) : xform)
        {
            if (_turned.TryGetValue(at, out var turned) && turned is { How: How.Goes, Goal: 1f } && HasComp<MobStateComponent>(at))
                return true;
        }

        return false;
    }

    private void Lighten()
    {
        foreach (var uid in _dark)
        {
            if (TryComp<PointLightComponent>(uid, out var light))
                _pointLights.SetContainerOccluded(uid, IsPutAway(uid), light);
        }

        _dark.Clear();
    }

    /// <summary>Whether something is in a thing that lets no light out.</summary>
    private bool IsPutAway(EntityUid uid)
    {
        while (_containers.TryGetContainingContainer((uid, null, null), out var container))
        {
            if (container.OccludesLight)
                return true;

            uid = container.Owner;
        }

        return false;
    }

    private bool Sees(EntityUid uid, float amount) => amount >= 1f || amount > 0f && amount >= WGCathedralSight.Point(Number(uid));

    /// <summary>What decides when a thing turns: its number on the network, or by the Long Road the place, which has copies.</summary>
    private int Number(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.Anchored && TryComp<WGCathedralLayerComponent>(xform.ParentUid, out var layer)
               && WGLongRoad.Number(xform.LocalPosition.Floored(), layer.Centre, layer.LongRoad) is { } number ? number : GetNetEntity(uid).Id;
    }

    private bool IsRobed(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "outerClothing", out var robe) && _tags.HasTag(robe.Value, RobeTag)
               && _inventory.TryGetSlotEntity(uid, "head", out var hood) && _tags.HasTag(hood.Value, HoodTag);
    }

    private void Turn(Entity<SpriteComponent> ent, How how, WGTwofoldComponent? twofold = null)
    {
        if (_turned.TryGetValue(ent, out var turned))
        {
            // Somebody has died, or put on a robe: first back to what they are.
            turned.Goal = turned.How == how ? 1f : 0f;
            Rejoin(ent, turned);
            return;
        }

        // Whatever isn't to be seen now has nothing to turn into.
        if (!ent.Comp.Visible)
            return;

        turned = new Turned { How = how, Goal = 1f, Alpha = ent.Comp.Color.A, Own = new float[Count(ent)] };
        for (var i = 0; i < turned.Own.Length; i++)
        {
            turned.Own[i] = _sprites.TryGetLayer(ent.AsNullable(), i, out var layer, false) ? layer.Color.A : 1f;
        }

        if (how == How.Swaps)
            turned.Added = Add(ent, twofold!.Sung);
        else if (how == How.Joins)
            turned.Added = Add(ent, new List<PrototypeLayerData> { twofold!.Sung[WGCathedralSight.Pick(GetNetEntity(ent).Id, twofold.Sung.Count)] });
        else if (how == How.Dresses && _proto.TryIndex<WGCathedralSungPrototype>(Look, out var look) && look.Outfits.Count > 0)
            turned.Added = Add(ent, Outfit(ent, look));

        turned.Light = twofold?.Light;

        _turned[ent] = turned;
        if (how is not (How.Swaps or How.Joins))
            return;

        var sung = how == How.Swaps ? twofold!.Sung : new List<PrototypeLayerData> { twofold!.Sung[WGCathedralSight.Pick(GetNetEntity(ent).Id, twofold.Sung.Count)] };
        for (var i = 0; i < sung.Count; i++)
        {
            if (sung[i].State is { } state && state.EndsWith('*'))
                (turned.Stars ??= new List<(int Layer, string State)>()).Add((i, state[..^1]));
        }

        turned.Joins = Joins(ent);
    }

    /// <summary>A neighbour has come into sight or gone since: what is sung joins it as the wall itself does.</summary>
    private void Rejoin(Entity<SpriteComponent> ent, Turned turned)
    {
        if (turned.Stars == null || Joins(ent) is var joins && joins == turned.Joins)
            return;

        turned.Joins = joins;
        foreach (var (layer, state) in turned.Stars)
        {
            if (_sprites.LayerMapTryGet(ent.AsNullable(), Key(layer), out var index, false))
                _sprites.LayerSetRsiState(ent.AsNullable(), index, state + joins);
        }
    }

    /// <summary>What somebody wears as they are sung, the same each time.</summary>
    private List<PrototypeLayerData> Outfit(EntityUid who, WGCathedralSungPrototype look)
    {
        var number = GetNetEntity(who).Id;
        var worn = new List<PrototypeLayerData>();
        if (HasComp<WGPilgrimComponent>(who) && look.Hair.Count > 0)
        {
            var hair = look.Hair[WGCathedralSight.Pick(number + 1, look.Hair.Count)];
            worn.Add(new PrototypeLayerData
            {
                RsiPath = hair.RsiPath.ToString(),
                State = hair.RsiState,
                Color = look.HairColors.Count > 0 ? look.HairColors[WGCathedralSight.Pick(number + 2, look.HairColors.Count)] : null,
            });
        }

        worn.AddRange(IsSteward(who) ? look.Steward : look.Outfits[WGCathedralSight.Pick(number, look.Outfits.Count)]);
        if (HasComp<WGPilgrimComponent>(who) && _feasts.On is { } feast)
            worn.AddRange(feast.WornSung);
        return worn;
    }

    /// <summary>A beadle: in the song they are a steward, with nothing in their hands but the lantern.</summary>
    private bool IsSteward(EntityUid who) => CompOrNull<WGPilgrimComponent>(who) is { Stave: true };

    private static int Count(Entity<SpriteComponent> ent)
    {
        var count = 0;
        foreach (var _ in ent.Comp.AllLayers)
        {
            count++;
        }

        return count;
    }

    private int Add(Entity<SpriteComponent> ent, List<PrototypeLayerData> layers)
    {
        for (var i = 0; i < layers.Count; i++)
        {
            var layer = _sprites.AddLayer(ent.AsNullable(), Joined(ent, layers[i]), null);
            _sprites.LayerSetColor(ent.AsNullable(), layer, (layers[i].Color ?? Color.White).WithAlpha(0f));
            // By name: clothes that are put on meanwhile push it along.
            _sprites.LayerMapSet(ent.AsNullable(), Key(i), layer);
        }

        return layers.Count;
    }

    /// <summary>A layer whose state ends in a star, with the end that how the thing joins its neighbours gives it.</summary>
    private PrototypeLayerData Joined(Entity<SpriteComponent> ent, PrototypeLayerData data)
    {
        if (data.State is not { } state || !state.EndsWith('*'))
            return data;

        return new PrototypeLayerData
        {
            Shader = data.Shader,
            RsiPath = data.RsiPath,
            State = state[..^1] + Joins(ent),
            Offset = data.Offset,
            Color = data.Color,
        };
    }

    /// <summary>The end that a thing's state has from how it joins its neighbours.</summary>
    private string Joins(Entity<SpriteComponent> ent)
    {
        if (TryComp<WGSmoothLayerComponent>(ent, out var second))
            return second.Joins;

        return TryComp<IconSmoothComponent>(ent, out var smooth) && _sprites.LayerGetRsiState(ent.AsNullable(), 0).Name is { } own
               && own.StartsWith(smooth.StateBase) ? own[smooth.StateBase.Length..] : "0";
    }

    private static string Key(int layer) => $"wg-sung-{layer}";

    /// <summary>Draws a thing as far as it has turned.</summary>
    private void Draw(Entity<SpriteComponent> ent, Turned turned)
    {
        var body = ent.AsNullable();
        if (turned.How == How.Goes)
        {
            _sprites.SetColor(body, ent.Comp.Color.WithAlpha(turned.Alpha * (1f - turned.At)));
            var hides = turned.At >= 1f;
            if (hides == turned.Hidden)
                return;

            turned.Hidden = hides;
            // Somebody may have put on a disguise since, and that hides them as well.
            _sprites.SetVisible(body, !hides && !HasComp<ChameleonDisguisedComponent>(ent));
            return;
        }

        for (var i = 0; i < turned.Added; i++)
        {
            if (_sprites.LayerMapTryGet(body, Key(i), out var layer, false))
                Fade(body, layer, turned.At);
        }

        if (turned.How == How.Swaps)
        {
            for (var i = 0; i < turned.Own.Length; i++)
            {
                Fade(body, i, turned.Own[i] * (1f - turned.At));
            }
        }
        else if (turned.How == How.Dresses)
        {
            Undress(ent, 1f - turned.At);
        }

        if (turned.Light is { } sung && TryComp<PointLightComponent>(ent, out var light))
            _lights.SetSung((ent, light), sung, turned.At);
    }

    /// <summary>Takes the robe and hood off somebody, and lets their hair be seen.</summary>
    private void Undress(Entity<SpriteComponent> ent, float left)
    {
        var body = ent.AsNullable();
        if (TryComp<InventorySlotsComponent>(ent, out var slots))
        {
            foreach (var slot in Covered)
            {
                if (!slots.VisualLayerKeys.TryGetValue(slot, out var keys))
                    continue;

                foreach (var key in keys)
                {
                    if (_sprites.LayerMapTryGet(body, key, out var layer, false))
                        Fade(body, layer, left);
                }
            }
        }

        if (_sprites.LayerMapTryGet(body, WGPilgrimLayer.Eyes, out var eyes, false))
            Fade(body, eyes, left);

        if (IsSteward(ent))
            PutDown(ent, left);

        // What they have with them for the feast is something else there.
        if (_feasts.On is not { WornSung.Count: 0 })
        {
            foreach (var key in new[] { WGPilgrimLayer.Feast, WGPilgrimLayer.Flame })
            {
                if (_sprites.LayerMapTryGet(body, key, out var worn, false))
                    Fade(body, worn, left);
            }
        }

        if (!TryComp<HumanoidAppearanceComponent>(ent, out var looks))
            return;

        var hidden = looks.HiddenLayers.ContainsKey(HumanoidVisualLayers.Hair);
        foreach (var marking in looks.MarkingSet.GetForwardEnumerator())
        {
            if (!_proto.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto) || proto.MarkingCategory != MarkingCategories.Hair)
                continue;

            foreach (var sprite in proto.Sprites)
            {
                if (sprite is SpriteSpecifier.Rsi rsi && _sprites.LayerMapTryGet(body, $"{marking.MarkingId}-{rsi.RsiState}", out var hair, false))
                    _sprites.LayerSetVisible(body, hair, !hidden || left < 0.5f);
            }
        }
    }

    /// <summary>Takes away what a steward has on their back and in their hands, all but a light.</summary>
    private void PutDown(Entity<SpriteComponent> ent, float left)
    {
        if (CompOrNull<InventorySlotsComponent>(ent)?.VisualLayerKeys.TryGetValue("back", out var back) == true)
            Fade(ent, back, left);

        if (!TryComp<HandsComponent>(ent, out var hands))
            return;

        foreach (var (name, held) in hands.WgHeldLayers)
        {
            if (_hands.TryGetHand(ent, name, out var hand, hands) && hand.HeldEntity is { } item && !HasComp<PointLightComponent>(item))
                Fade(ent, held, left);
        }
    }

    private void Fade(Entity<SpriteComponent> ent, HashSet<string> keys, float alpha)
    {
        foreach (var key in keys)
        {
            if (_sprites.LayerMapTryGet(ent.AsNullable(), key, out var layer, false))
                Fade(ent.AsNullable(), layer, alpha);
        }
    }

    private void Fade(Entity<SpriteComponent?> ent, int index, float alpha)
    {
        if (_sprites.TryGetLayer(ent, index, out var layer, false))
            _sprites.LayerSetColor(ent, index, layer.Color.WithAlpha(alpha));
    }

    /// <summary>Takes what the song put on a thing off it again.</summary>
    private void Restore(Entity<SpriteComponent> ent, Turned turned)
    {
        for (var i = 0; i < turned.Added; i++)
        {
            _sprites.RemoveLayer(ent.AsNullable(), Key(i), false);
        }
    }

    private void Leave()
    {
        _here = false;
        foreach (var (uid, turned) in _turned)
        {
            if (!TryComp<SpriteComponent>(uid, out var sprite))
                continue;

            turned.At = 0f;
            Draw((uid, sprite), turned);
            Restore((uid, sprite), turned);
        }

        _turned.Clear();
        Lighten();
    }
}
