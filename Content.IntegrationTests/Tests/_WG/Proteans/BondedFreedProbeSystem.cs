using System.Collections.Generic;
using Content.Shared._WG.Proteans;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Records every bonded Protean freed, from the broadcast, so a test can see the event part 2 listens for.</summary>
[Reflect(false)]
public sealed class BondedFreedProbeSystem : EntitySystem
{
    public readonly List<WGProteanBondedFreedEvent> Freed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProteanBondedFreedEvent>(OnFreed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Freed.Clear());
    }

    private void OnFreed(ref WGProteanBondedFreedEvent ev)
    {
        Freed.Add(ev);
    }
}
