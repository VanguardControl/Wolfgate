using Content.Client.Clickable;

namespace Content.Client._WG.Cathedral.People;

/// <summary>A picture that is drawn in the place of somebody's own. To click it is to click them.</summary>
[RegisterComponent]
public sealed partial class WGStandInComponent : Component
{
    /// <summary>Whom it stands in for. Null while nobody is really there.</summary>
    [ViewVariables]
    public EntityUid? Of;
}

/// <summary>Finds who is meant when the mouse is over such a picture, for a click and for the right-click menu.</summary>
public sealed partial class WGStandInSystem : EntitySystem
{
    [Dependency] private EntityQuery<WGStandInComponent> _pictures = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    /// <summary>Has a picture stand in for somebody, or for nobody, and gives it a name for the right-click menu.</summary>
    public WGStandInComponent Stand(EntityUid picture, EntityUid? of, string name, string description)
    {
        EnsureComp<ClickableComponent>(picture);
        var stand = EnsureComp<WGStandInComponent>(picture);
        stand.Of = of;
        _meta.SetEntityName(picture, name);
        _meta.SetEntityDescription(picture, description);
        return stand;
    }

    /// <summary>Who is meant by clicking each of these. A picture of nobody can't be clicked.</summary>
    public IEnumerable<EntityUid> Clicked(IEnumerable<EntityUid> found)
    {
        foreach (var uid in found)
        {
            if (!_pictures.TryComp(uid, out var stand))
                yield return uid;
            else if (Whom(stand) is { } meant)
                yield return meant;
        }
    }

    /// <summary>Puts whoever is meant into a right-click menu in the place of their picture. A picture of nobody stays, under its own name.</summary>
    public void List(List<EntityUid> found)
    {
        for (var i = found.Count - 1; i >= 0; i--)
        {
            if (!_pictures.TryComp(found[i], out var stand) || Whom(stand) is not { } meant)
                continue;

            if (found.Contains(meant))
                found.RemoveAt(i);
            else
                found[i] = meant;
        }
    }

    private EntityUid? Whom(WGStandInComponent stand)
    {
        return stand.Of is { } of && !TerminatingOrDeleted(of) ? of : null;
    }
}
