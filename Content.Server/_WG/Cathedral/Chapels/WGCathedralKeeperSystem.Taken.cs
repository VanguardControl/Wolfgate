using System.Linq;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Mobs.Components;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>On a player who keeps a post that stood empty. As long as they do, what is kept there goes on.</summary>
[RegisterComponent, Access(typeof(WGCathedralKeeperSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGTookPostComponent : Component
{
    [ViewVariables]
    public WGCathedralChapelKind Kind;

    [ViewVariables]
    public int Post;
}

/// <summary>Posts a returned player has taken. Nobody else comes to them and their work isn't judged.</summary>
public sealed partial class WGCathedralKeeperSystem
{
    /// <summary>Tiles from a post at which it can be taken, and at which it has been left.</summary>
    private const float Takes = 2f, Leaves = 5f;

    /// <summary>The post beside somebody that nobody keeps, even if somebody is on their way to it; null if there is none.</summary>
    public (WGCathedralChapelKind Kind, int Post)? EmptyPost(EntityUid uid)
    {
        if (_chapels.Near(uid) is not { State: WGChapelState.Stands } chapel)
            return null;

        for (var i = 0; i < chapel.Posts.Count; i++)
        {
            if (chapel.Posts[i] is { Keeper: null } post && Within(uid, post.Round[0], Takes))
                return (chapel.Kind, i);
        }

        return null;
    }

    /// <summary>Has somebody take the empty post beside them. Whoever was on their way to it goes home. Which chapel's it is; null if there is none.</summary>
    public WGCathedralChapelKind? Take(EntityUid uid)
    {
        if (HasComp<WGTookPostComponent>(uid) || EmptyPost(uid) is not { } empty || !_chapels.TryGet(empty.Kind, out _, out var chapel))
            return null;

        if (chapel.Posts[empty.Post].Coming is { } late && TryComp<WGCathedralKeeperComponent>(late, out var coming))
            SendHome((late, coming), chapel);
        var took = AddComp<WGTookPostComponent>(uid);
        (took.Kind, took.Post) = (empty.Kind, empty.Post);
        chapel.Posts[empty.Post].Keeper = uid;
        Log.Info($"{ToPrettyString(uid)} has taken a post of the {empty.Kind}.");
        return empty.Kind;
    }

    /// <summary>Has whoever took a post leave it.</summary>
    public void Leave(EntityUid uid)
    {
        if (!TryComp<WGTookPostComponent>(uid, out var took))
            return;

        if (_chapels.TryGet(took.Kind, out _, out var chapel))
            Vacate(chapel, uid, _timing.CurTime);
        RemComp<WGTookPostComponent>(uid);
    }

    /// <summary>The player who keeps a chapel's first post; null if it isn't one who does.</summary>
    public EntityUid? Taker(WGCathedralChapelKind kind)
    {
        return _chapels.TryGet(kind, out _, out var chapel) ? chapel.Posts.Select(post => post.Keeper).FirstOrDefault(HasComp<WGTookPostComponent>) : null;
    }

    /// <summary>A post is left by walking away from it, going down, or losing the chapel.</summary>
    private void MindTaken()
    {
        var all = EntityQueryEnumerator<WGTookPostComponent>();
        var left = new List<EntityUid>();
        while (all.MoveNext(out var uid, out var took))
        {
            if (!_mobs.IsAlive(uid) || !_chapels.TryGet(took.Kind, out _, out var chapel) || chapel.State != WGChapelState.Stands
                || !chapel.Posts[took.Post].Round.Any(place => Within(uid, place, Leaves)))
                left.Add(uid);
        }

        foreach (var uid in left)
        {
            Leave(uid);
        }
    }
}
