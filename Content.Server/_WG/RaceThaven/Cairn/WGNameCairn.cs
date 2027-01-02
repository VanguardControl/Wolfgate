using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Server._WG.RaceThaven.Cairn;

/// <summary>Puts its builder's name on a cairn just built.</summary>
[UsedImplicitly, DataDefinition]
public sealed partial class WGNameCairn : IGraphAction
{
    public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
    {
        if (userUid is { } user)
            entityManager.System<WGCairnSystem>().SetBuilder(uid, user);
    }
}
