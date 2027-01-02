using System.IO;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>Reads an exported character without its personal file.</summary>
    public HumanoidCharacterProfile FromStream(Stream stream, ICommonSession session)
    {
        return FromStream(stream, session, out _);
    }

    /// <summary>The file in an export with only what may be in it, or null for an export without one.</summary>
    private WGPersonalFileData? WgImportedFile(HumanoidProfileExport export)
    {
        return export.PersonalFile == null
            ? null
            : WGPersonalFileRules.Clean(export.PersonalFile, _proto, _cfgManager.GetCVar(WGPersonalFileCVars.MaxLength));
    }
}
