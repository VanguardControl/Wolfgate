using System.Collections.Generic;
using Content.Shared.Popups;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Records the popups a connected test client is sent and what each is over, only while a test asks it to.</summary>
public sealed partial class ProteanPopupProbeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;

    private bool _recording;

    /// <summary>Every entity popup received while recording, oldest first.</summary>
    public readonly List<(string Message, NetEntity Uid)> Received = new();

    public override void Initialize()
    {
        base.Initialize();

        if (_net.IsClient)
            SubscribeNetworkEvent<PopupEntityEvent>(OnPopup);
    }

    /// <summary>Clears what was recorded and starts recording.</summary>
    public void Start()
    {
        Received.Clear();
        _recording = true;
    }

    /// <summary>Stops recording and drops what was recorded.</summary>
    public void Stop()
    {
        _recording = false;
        Received.Clear();
    }

    private void OnPopup(PopupEntityEvent ev)
    {
        if (_recording)
            Received.Add((ev.Message, ev.Uid));
    }
}
