namespace Content.Server._WG.Encounters.Components;

/// <summary>
/// On an NPC hull: it offers no ghost roles. Its AI core brains aren't reopened when empty and lose a role they come
/// back with, such as after a ship repair rebuilds the core (<c>WGAiCoreGhostRoleSystem</c>).
/// </summary>
[RegisterComponent]
public sealed partial class WGNoGhostRolesComponent : Component;
