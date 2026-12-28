using Content.Shared._WG.Blueprints;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Research.Systems;

public abstract partial class SharedResearchSystem
{
    /// <summary>
    /// Whether technology is recovered by pattern hunts now; otherwise points research works as before. The server decides
    /// it and tells its clients. A client that hasn't been told yet takes hunts to be on, as they are in most rounds.
    /// </summary>
    public bool WGHunting { get; private set; } = true;

    private Dictionary<string, int>? _wgHuntTiers;
    private bool _wgReloadSubscribed;

    /// <summary>Sets <see cref="WGHunting"/>, and tells the systems on this side if that is news to them.</summary>
    public void WGSetHunting(bool hunting)
    {
        if (WGHunting == hunting)
            return;

        WGHunting = hunting;
        var ev = new WGHuntingModeChangedEvent(hunting);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Hunt tier of each technology a blueprint pattern recovers.</summary>
    private Dictionary<string, int> WGHuntTiers()
    {
        if (_wgHuntTiers != null)
            return _wgHuntTiers;

        _wgHuntTiers = new Dictionary<string, int>();
        foreach (var pattern in PrototypeManager.EnumeratePrototypes<WGBlueprintPatternPrototype>())
        {
            if (pattern.Technology is { } tech)
                _wgHuntTiers[tech] = pattern.Tier;
        }

        if (!_wgReloadSubscribed)
        {
            PrototypeManager.PrototypesReloaded += WGOnPrototypesReloaded;
            _wgReloadSubscribed = true;
        }

        return _wgHuntTiers;
    }

    /// <summary>Whether a blueprint pattern names the technology, so only a hunt can unlock it.</summary>
    public bool WGIsHuntOnly(string technology)
    {
        return WGHunting && WGHuntTiers().ContainsKey(technology);
    }

    /// <summary>Whether a thief can take the technology: not one every server starts with, while they do.</summary>
    public bool WGCanBeStolen(string technology)
    {
        return !WGHunting || !PrototypeManager.TryIndex<TechnologyPrototype>(technology, out var tech) || tech.Tier > 1;
    }

    /// <summary>How the technology is obtained: its discipline and hunt while hunts are on, else its point cost.</summary>
    public void WGAddRecoveryLine(FormattedMessage description, TechnologyPrototype technology)
    {
        if (!WGHunting)
        {
            description.AddMarkupOrThrow(Loc.GetString("research-console-cost", ("amount", technology.Cost)));
            return;
        }

        var discipline = PrototypeManager.Index(technology.Discipline);
        var tier = WGHuntTiers().GetValueOrDefault(technology.ID);
        description.AddMarkupOrThrow(Loc.GetString("wg-codex-recovered-by", ("tier", tier), ("color", discipline.Color),
            ("discipline", Loc.GetString(discipline.Name))));
    }

    private void WGOnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGBlueprintPatternPrototype>())
            _wgHuntTiers = null;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (_wgReloadSubscribed)
            PrototypeManager.PrototypesReloaded -= WGOnPrototypesReloaded;
        _wgReloadSubscribed = false;
    }
}
