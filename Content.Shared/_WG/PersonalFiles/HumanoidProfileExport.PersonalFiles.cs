using Content.Shared._WG.PersonalFiles;

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidProfileExport
{
    /// <summary>The character's personal file, which is no part of the profile. Null in an export without one.</summary>
    [DataField]
    public WGPersonalFileData? PersonalFile;
}
