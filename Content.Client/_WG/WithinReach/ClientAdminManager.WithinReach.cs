namespace Content.Client.Administration.Managers;

public sealed partial class ClientAdminManager
{
    /// <summary>
    /// Whether the player has admin rights, active or not. <c>IsAdmin</c> says no to an admin
    /// who is de-adminned, even when asked to count them.
    /// </summary>
    public bool WgHasRights => _adminData != null;
}
