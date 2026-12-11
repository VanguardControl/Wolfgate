using System.Collections.Generic;
using Content.Shared._WG.Proteans;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Records every kept Protean freed, from the broadcast, so a test can see the event part 2 listens for.</summary>
[Reflect(false)]
public sealed class KeptFreedProbeSystem : EntitySystem
{
    public readonly List<WGProteanKeptFreedEvent> Freed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProteanKeptFreedEvent>(OnFreed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Freed.Clear());
    }

    private void OnFreed(ref WGProteanKeptFreedEvent ev)
    {
        Freed.Add(ev);
    }
}
