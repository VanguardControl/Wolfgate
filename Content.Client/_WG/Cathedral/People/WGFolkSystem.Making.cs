using System.Linq;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client.Inventory;
using Content.Client.Lobby;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.GameObjects.SpriteComponent;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Cathedral.People;

/// <summary>How each of the folk is made, and how a copy of them is put on somebody.</summary>
public sealed partial class WGFolkSystem
{
    private const string Hood = "head", Shoes = "shoes", Thin = "thin-";

    /// <summary>The washer has seen to every face, and to every eye.</summary>
    private static readonly Color Scrubbed = Color.FromHex("#efe9e4"), Lids = Color.FromHex("#605d5b");

    /// <summary>What a robe covers whole.</summary>
    private static readonly HumanoidVisualLayers[] UnderRobe =
        { HumanoidVisualLayers.LArm, HumanoidVisualLayers.RArm, HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RLeg };

    /// <summary>What comes out from under it.</summary>
    private static readonly HumanoidVisualLayers[] Bare =
        { HumanoidVisualLayers.LHand, HumanoidVisualLayers.RHand, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot };

    /// <summary>What is left of the colour of their hands and feet. Under the lamps they would be the brightest things in the nave.</summary>
    private const float Pale = 0.45f;

    private readonly Dictionary<Who, Made?> _made = new();

    /// <summary>People who aren't of the folk, by whose looks they are.</summary>
    private readonly Dictionary<EntityUid, Made?> _people = new();

    private readonly Queue<Who> _ahead = new();

    /// <summary>One is made in a frame, and this frame's has been.</summary>
    private bool _spent;

    /// <summary>Somebody who is to be seen already had to wait for the next frame.</summary>
    private bool _waits;

    private readonly record struct Who(ProtoId<WGFolkSetPrototype> Set, int Number, WGFolkDress Dress);

    /// <summary>One of the folk, dressed. Whoever is given a copy has the same layers in the same places.</summary>
    private sealed class Made
    {
        public EntityUid Uid;
        public WGFolkPrototype Folk = default!;

        /// <summary>What turns with their head, and how far up each of it is.</summary>
        public readonly List<(int Layer, Vector2 Offset)> Head = new();

        /// <summary>What is white of a face that can be seen from behind, and the colour it has there.</summary>
        public readonly List<(int Layer, Color Own)> Face = new();

        public readonly List<int> Feet = new();

        /// <summary>How somebody with a body of their own making is drawn from each side.</summary>
        public BodyRigStill? Still;
    }

    /// <summary>Those who come here will see all of them, so they are made before anybody is in sight.</summary>
    private void Arrive()
    {
        _here = true;
        _ahead.Clear();
        foreach (var dress in Enum.GetValues<WGFolkDress>())
        {
            foreach (var set in _proto.EnumeratePrototypes<WGFolkSetPrototype>())
            {
                for (var i = 0; i < set.Folk.Count; i++)
                {
                    _ahead.Enqueue(new Who(set.ID, i, dress));
                }
            }
        }
    }

    /// <summary>Makes the next of them, if nobody had to be made in this frame and nobody waits to be.</summary>
    private void Ahead()
    {
        if (_waits)
        {
            _waits = false;
            return;
        }

        while (!_spent && _ahead.TryDequeue(out var who))
        {
            Get(who);
        }
    }

    private void Unmake()
    {
        foreach (var made in _made.Values.Concat(_people.Values))
        {
            if (made != null && !TerminatingOrDeleted(made.Uid))
                Del(made.Uid);
        }

        _made.Clear();
        _people.Clear();
        _ahead.Clear();
    }

    /// <summary>One of the folk as they are dressed, to be copied. They are gone once nobody here looks at the Shard.</summary>
    public EntityUid? Draw(ProtoId<WGFolkSetPrototype> set, int number, WGFolkDress dress)
    {
        _spent = false;
        return Get(new Who(set, number, dress))?.Uid;
    }

    /// <summary>One of the folk as they are dressed, or nobody if they haven't been made yet.</summary>
    private Made? Get(Who who)
    {
        if (_proto.TryIndex(who.Set, out var set))
            who = who with { Number = WGFolk.Of(who.Number, set.Folk.Count) };
        // A jump in a replay takes everything with it that only this client has.
        if (_made.TryGetValue(who, out var made) && (made == null || !TerminatingOrDeleted(made.Uid)))
            return made;

        if (_spent)
            return null;

        _spent = true;
        return _made[who] = Make(who);
    }

    /// <summary>Somebody as they made themselves, in the best that one of the folk has. Nobody if they haven't been made yet.</summary>
    private Made? Get(EntityUid whose, WGCrewPortrait look)
    {
        if (_people.TryGetValue(whose, out var made) && (made == null || !TerminatingOrDeleted(made.Uid)))
            return made;

        _waits = _spent;
        if (_spent)
            return null;

        _spent = true;
        return _people[whose] = Make(look);
    }

    /// <summary>Puts a sprite on somebody as a visitor made themselves. False until there is one, which takes a frame.</summary>
    public bool Draw(EntityUid whose, WGCrewPortrait look, Entity<SpriteComponent> to, out BodyRigStill? still)
    {
        var made = Get(whose, look);
        still = made?.Still;
        if (made == null)
            return false;

        Dress(to, made);
        return true;
    }

    private Made? Make(WGCrewPortrait look)
    {
        if (!_proto.TryIndex(Shard, out var set))
            return null;

        var folk = set.Folk.Select(one => _proto.Index(one)).OrderBy(one => _proto.Index(one.Profile).Profile.Sex == look.Sex ? 0 : 1).FirstOrDefault();
        return folk == null ? null : Make(folk, HumanoidCharacterProfile.DefaultWithSpecies(look.Species).WithSex(look.Sex)
            .WithCharacterAppearance(look.Appearance).WithBodyRig(look.BodyRig), WGFolkDress.Best);
    }

    private Made? Make(Who who)
    {
        if (!_proto.TryIndex(who.Set, out var set) || set.Folk.Count == 0 || !_proto.TryIndex(set.Folk[who.Number], out var folk)
            || !_proto.TryIndex(folk.Profile, out var looks))
        {
            Log.Error($"There is no {who.Number} among {who.Set}.");
            return null;
        }

        return Make(folk, who.Dress == WGFolkDress.Robe ? WGFolk.Shaved(looks.Profile) : looks.Profile, who.Dress);
    }

    /// <summary>Somebody with these looks, in what one of the folk wears.</summary>
    private Made Make(WGFolkPrototype folk, HumanoidCharacterProfile profile, WGFolkDress dress)
    {
        var robed = dress == WGFolkDress.Robe;
        var doll = _ui.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
        var gear = dress switch
        {
            WGFolkDress.Robe => folk.Robe,
            WGFolkDress.Best => folk.Best,
            _ => folk.Work,
        };
        _spawning.EquipStartingGear(doll, gear, raiseEvent: false);
        if (robed && folk.Bare && _inventory.TryUnequip(doll, Hood, out var hood, silent: true, force: true, reparent: false))
            Del(hood.Value);

        var body = new Entity<SpriteComponent?>(doll, Comp<SpriteComponent>(doll));
        var still = _rigs.StillOf(body);
        // A profile has a height of its own and forgets that of the species. A body of somebody's own making has one already.
        if (still == null && _proto.TryIndex<SpeciesPrototype>(profile.Species, out var species)
            && _proto.Index(species.DollPrototype).TryComp<SpriteComponent>(out var own, EntityManager.ComponentFactory))
            _sprites.SetScale(body, own.Scale);

        var made = new Made { Uid = Spawn(Clone, MapCoordinates.Nullspace), Folk = folk, Still = still };
        Sort(body, made, robed);
        _sprites.CopySprite(body, made.Uid);
        Comp<SpriteComponent>(made.Uid).NoRotation = true;
        // What they wear goes with them.
        Del(doll);
        return made;
    }

    /// <summary>Finds out what of somebody is their head and what their feet, and sees to their face.</summary>
    private void Sort(Entity<SpriteComponent?> body, Made made, bool robed)
    {
        foreach (var part in Enum.GetValues<HumanoidVisualLayers>())
        {
            if (_sprites.LayerMapTryGet(body, part, out var layer, false))
                Sort(body, made, part, layer, robed);
        }

        if (TryComp<HumanoidAppearanceComponent>(body, out var looks))
        {
            foreach (var marking in looks.MarkingSet.GetForwardEnumerator())
            {
                if (!_proto.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto))
                    continue;

                foreach (var sprite in proto.Sprites)
                {
                    if (sprite is not SpriteSpecifier.Rsi rsi || !_sprites.LayerMapTryGet(body, $"{marking.MarkingId}-{rsi.RsiState}", out var layer, false))
                        continue;

                    var part = proto.Layering != null && proto.Layering.TryGetValue(rsi.RsiState, out var name)
                               && Enum.TryParse<HumanoidVisualLayers>(name, out var other) ? other : proto.BodyPart;
                    Sort(body, made, part, layer, robed);
                }
            }
        }

        if (!TryComp<InventorySlotsComponent>(body, out var slots))
            return;

        foreach (var (slot, keys) in slots.VisualLayerKeys)
        {
            foreach (var key in keys)
            {
                if (!_sprites.LayerMapTryGet(body, key, out var layer, false))
                    continue;

                if (slot == Shoes)
                    made.Feet.Add(layer);
                if (Array.IndexOf(WGFolk.HeadSlots, slot) < 0)
                    continue;

                made.Head.Add((layer, _sprites.TryGetLayer(body, layer, out var worn, false) ? worn.Offset : Vector2.Zero));
                // In here there is a face in each hood.
                if (robed && slot == Hood && worn is { ActualRsi: { } rsi, State.Name: { } state } && rsi.TryGetState(Thin + state, out _))
                    _sprites.LayerSetRsiState(body, layer, Thin + state);
            }
        }
    }

    private void Sort(Entity<SpriteComponent?> body, Made made, HumanoidVisualLayers part, int layer, bool robed)
    {
        if (!_sprites.TryGetLayer(body, layer, out var drawn, false))
            return;

        if (WGFolk.IsHead(part))
            made.Head.Add((layer, drawn.Offset));
        if (part is HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot)
            made.Feet.Add(layer);
        if (!robed)
            return;

        if (Array.IndexOf(UnderRobe, part) >= 0)
            _sprites.LayerSetVisible(body, layer, false);
        else if (part == HumanoidVisualLayers.Eyes)
            _sprites.LayerSetColor(body, layer, Lids);
        else if (Array.IndexOf(Bare, part) >= 0)
            _sprites.LayerSetColor(body, layer, Paled(drawn.Color));
        else if (part is HumanoidVisualLayers.Head or HumanoidVisualLayers.Snout)
        {
            if (made.Folk.Bare)
                made.Face.Add((layer, drawn.Color));
            else
                _sprites.LayerSetColor(body, layer, Scrubbed);
        }
    }

    private static Color Paled(Color skin)
    {
        var hsv = Color.ToHsv(skin);
        return Color.FromHsv(hsv with { Y = hsv.Y * Pale });
    }

    /// <summary>Gives somebody the looks of one of the folk. What has to do with where they are stays their own.</summary>
    private void Dress(Entity<SpriteComponent> ent, Made made)
    {
        var (depth, offset, rotation) = (ent.Comp.DrawDepth, ent.Comp.Offset, ent.Comp.Rotation);
        var body = ent.AsNullable();
        _sprites.CopySprite(made.Uid, body);
        _sprites.SetDrawDepth(body, depth);
        _sprites.SetOffset(body, offset);
        _sprites.SetRotation(body, rotation);
        _sprites.SetVisible(body, true);
        ent.Comp.NoRotation = true;
    }

    /// <summary>Sits somebody down where they are, as the screen lies.</summary>
    private void Place(Entity<SpriteComponent> ent, Made made, WGSeatedLook look, int seat, Vector2 moved = default)
    {
        var body = ent.AsNullable();
        _sprites.SetDrawDepth(body, look.Under ? seat - 1 : (int) DrawDepth.Mobs);
        _sprites.SetOffset(body, look.Offset + moved);
        foreach (var foot in made.Feet)
        {
            _sprites.LayerSetVisible(body, foot, look.Feet);
        }
    }

    /// <summary>Turns somebody's head, with all that is on it. Asleep, some of them hang theirs.</summary>
    private void Heads(Entity<SpriteComponent> ent, Made made, WGLook look, bool woken)
    {
        var body = ent.AsNullable();
        var way = look switch
        {
            WGLook.Left => DirectionOffset.CounterClockwise,
            WGLook.Right => DirectionOffset.Clockwise,
            _ => DirectionOffset.None,
        };
        var bow = look == WGLook.Ahead && !woken ? new Vector2(0f, -made.Folk.Bow / (float) EyeManager.PixelsPerMeter) : Vector2.Zero;
        foreach (var (layer, offset) in made.Head)
        {
            _sprites.LayerSetDirOffset(body, layer, way);
            _sprites.LayerSetOffset(body, layer, offset + bow);
        }

        foreach (var (layer, own) in made.Face)
        {
            _sprites.LayerSetColor(body, layer, look == WGLook.Ahead ? own : Scrubbed);
        }

        _pilgrims.Open(body, woken, way);
    }
}
