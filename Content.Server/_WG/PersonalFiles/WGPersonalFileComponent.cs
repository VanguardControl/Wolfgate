namespace Content.Server._WG.PersonalFiles;

/// <summary>Which file in this round's register a body arrived with. It stays with the body, whoever they pass for.</summary>
[RegisterComponent, Access(typeof(WGPersonalFileSystem))]
public sealed partial class WGPersonalFileComponent : Component
{
    /// <summary>The number of the file in the register.</summary>
    [ViewVariables]
    public int Number;
}
