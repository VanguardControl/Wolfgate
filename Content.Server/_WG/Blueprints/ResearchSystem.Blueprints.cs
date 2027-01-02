using Content.Server._WG.Blueprints;
using Content.Server.Research.Components;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;

namespace Content.Server.Research.Systems;

public sealed partial class ResearchSystem
{
    [Dependency] private WGBlueprintSystem _wgBlueprints = default!;
    [Dependency] private WGBlueprintTallySystem _wgTally = default!;

    /// <summary>The recipe of the decoding array's board, known to every server while hunts are on.</summary>
    public const string WGArrayRecipe = "WGDecodingArrayCircuitboard";

    /// <summary>What a powered data farm earns its server in a second.</summary>
    private int WGFarmPoints(Entity<ResearchPointSourceComponent> farm, EntityUid server)
    {
        var points = farm.Comp.PointsPerSecond;
        if (WGHunting)
            points = _wgBlueprints.IsFactionStation(server) ? Math.Min(points, farm.Comp.HuntingPointsPerSecond) : 0;

        WGCountPoints(WGPointSource.Farm, points);
        return points;
    }

    /// <summary>
    /// Whether somebody may take a server's points at a machine linked to it, such as a disk printer. While hunts are on that
    /// asks for what buying technology does, and says why not; with them off anybody may.
    /// </summary>
    public bool WGMaySpend(EntityUid machine, EntityUid server, EntityUid user)
    {
        if (!WGHunting || _wgBlueprints.SpendRefusal(user, machine, server) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), machine, user, PopupType.MediumCaution);
        return false;
    }

    /// <summary>Counts points a server has earned towards the round's tally.</summary>
    public void WGCountPoints(WGPointSource source, int points)
    {
        _wgTally.CountPoints(source, points);
    }

    /// <summary>Unlocks every tier-1 technology of the server's disciplines and the decoding array, free, while hunts are on.</summary>
    public void WGGrantBasicTechnologies(EntityUid server, TechnologyDatabaseComponent? db = null)
    {
        if (!WGHunting || !Resolve(server, ref db, false))
            return;

        var supported = db.SupportedDisciplines;
        var unlocked = db.UnlockedTechnologies;
        var added = false;
        foreach (var tech in PrototypeManager.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (tech.Tier != 1 || tech.Hidden || unlocked.Contains(tech.ID) || !supported.Contains(tech.Discipline))
                continue;

            AddTechnology(server, tech, db);
            added = true;
        }

        if (added)
            UpdateTechnologyCards(server, db);

        var recipes = db.UnlockedRecipes;
        if (!recipes.Contains(WGArrayRecipe))
            AddLatheRecipe(server, WGArrayRecipe, db);
    }
}
