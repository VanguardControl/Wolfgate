using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Eui;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>How a psion is shown their paths: the awakening, or the plain window.</summary>
public interface IWGPsionicPaths
{
    /// <summary>Something to tell the server: answers, a choice, a path let go.</summary>
    event Action<EuiMessageBase>? OnSay;

    /// <summary>The psion has had enough.</summary>
    event Action? OnLeave;

    void Set(WGPsionicChoiceState state);

    /// <summary>The server has ended it.</summary>
    void Leave();
}
