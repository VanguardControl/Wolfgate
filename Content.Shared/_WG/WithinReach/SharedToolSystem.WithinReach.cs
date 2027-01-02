using Content.Shared.Tools.Components;

namespace Content.Shared.Tools.Systems;

public abstract partial class SharedToolSystem
{
    /// <summary>Whether a tool that no entity need have, such as a prototype's, does a certain kind of work.</summary>
    public static bool WgHasQuality(ToolComponent tool, string quality)
    {
        return tool.Qualities.Contains(quality);
    }
}
