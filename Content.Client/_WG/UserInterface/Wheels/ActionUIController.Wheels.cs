namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>How long after a click on an action's button a wheel still counts as opened by it; the server may be asked first.</summary>
    private static readonly TimeSpan WgClickMemory = TimeSpan.FromSeconds(1.5);

    /// <summary>When an action was last used by a click on its button. Null once one is used by hotkey.</summary>
    private TimeSpan? _wgClicked;

    /// <summary>Whether what opens now was asked for with a click on the action bar or in the actions window.</summary>
    public bool WgFromButton => _wgClicked is { } clicked && _timing.RealTime - clicked < WgClickMemory;

    private void WgNoteClick()
    {
        _wgClicked = _timing.RealTime;
    }
}
