using Content.Shared.Research.Components;
using Content.Shared.Research.Systems;
using Robust.Shared.Random;

namespace Content.Server.Research.Systems;

public sealed partial class ResearchStealerSystem : SharedResearchStealerSystem
{
    [Dependency] private SharedResearchSystem _research = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ResearchStealerComponent, ResearchStealDoAfterEvent>(OnDoAfter);
    }

    private void OnDoAfter(EntityUid uid, ResearchStealerComponent comp, ResearchStealDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target == null)
            return;

        var target = args.Target.Value;

        if (!TryComp<TechnologyDatabaseComponent>(target, out var database))
            return;

        var ev = new ResearchStolenEvent(uid, target, new());
        var count = _random.Next(comp.MinToSteal, comp.MaxToSteal + 1);
        for (var i = 0; i < count; i++)
        {
            // WOLFGATE(Blueprints) START: what every server starts with can't be had again, so it can't be stolen
            // if (database.UnlockedTechnologies.Count == 0)
            //     break;
            //
            // var toRemove = _random.Pick(database.UnlockedTechnologies);
            var stealable = new List<string>();
            foreach (var known in database.UnlockedTechnologies)
            {
                if (_research.WGCanBeStolen(known))
                    stealable.Add(known);
            }

            if (stealable.Count == 0)
                break;

            var toRemove = _random.Pick(stealable);
            // WOLFGATE END
            if (_research.TryRemoveTechnology((target, database), toRemove))
                ev.Techs.Add(toRemove);
        }
        RaiseLocalEvent(uid, ref ev);

        args.Handled = true;
    }
}

/// <summary>
/// Event raised on the user when research is stolen from a RND server.
/// Techs contains every technology id researched.
/// </summary>
[ByRefEvent]
public record struct ResearchStolenEvent(EntityUid Used, EntityUid Target, List<string> Techs);
