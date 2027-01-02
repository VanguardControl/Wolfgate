using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.Research.Systems;

public sealed partial class ResearchSystem
{
    /// <summary>Whether a research server can study a discipline at all.</summary>
    public bool Studies(Entity<TechnologyDatabaseComponent?> server, ProtoId<TechDisciplinePrototype> discipline)
    {
        return Resolve(server, ref server.Comp, false) && server.Comp.SupportedDisciplines.Contains(discipline);
    }

    /// <summary>Opens another discipline on a research server, and on every console and lathe that follows it.</summary>
    public void AddDiscipline(Entity<TechnologyDatabaseComponent?> server, ProtoId<TechDisciplinePrototype> discipline)
    {
        if (!Resolve(server, ref server.Comp) || server.Comp.SupportedDisciplines.Contains(discipline))
            return;

        // A new list, as consoles hold the server's own.
        server.Comp.SupportedDisciplines = new List<string>(server.Comp.SupportedDisciplines) { discipline };
        UpdateTechnologyCards(server, server.Comp);

        var ev = new TechnologyDatabaseModifiedEvent();
        RaiseLocalEvent(server, ref ev);
    }
}
