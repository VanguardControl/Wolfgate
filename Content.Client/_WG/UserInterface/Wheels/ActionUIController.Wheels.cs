namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>
    /// Whether the last action used was clicked, on the action bar or in the actions window, instead of used by hotkey. It has no
    /// time limit, since the server may take a while to open what the action asked for.
    /// </summary>
    public bool WgFromButton { get; private set; }
}
