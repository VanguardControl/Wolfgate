using Content.Client._WG.Guidebook.Layout;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>Applies the guide layouts, shows the single rules under the ruleset and gives rows their icons.</summary>
    partial void InitLayout()
    {
        var layout = _entMan.System<WGGuideLayoutSystem>();

        // A caller that picks its own roots or a forced root gets its tree as asked, less the hidden entries.
        TreeBuilder.AddShaper(shape => layout.Apply(shape, _rootEntries == null && _forceRoot == null));

        var inner = TreeBuilder.Visibility ?? TreeBuilder.StockVisible;
        TreeBuilder.Visibility = layout.WithRules(inner);
        TreeBuilder.IconFor = entry => layout.IconFor(TreeBuilder, entry);
    }
}
