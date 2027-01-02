using Content.Shared._WG.Rests;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Cathedral;

/// <summary>How the Monolithian Shard behaves: its gate, its clock and where it may rise.</summary>
[Prototype("wgCathedral")]
public sealed partial class WGCathedralPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The pocket the Shard hangs in while it is under.</summary>
    [DataField]
    public ProtoId<WGPocketPrototype> Pocket = "WGPocketCathedral";

    /// <summary>How far from the sector's centre its gate stands, in metres.</summary>
    [DataField]
    public float GateNearest = 100000f;

    [DataField]
    public float GateFarthest = 118000f;

    /// <summary>How far its gate keeps from every Rest, and from any grid.</summary>
    [DataField]
    public float GateFromRests = 20000f;

    [DataField]
    public float GateFromGrids = 5000f;

    /// <summary>How far round its gate the Coda stops playing tricks.</summary>
    [DataField]
    public float Quiet = 2000f;

    /// <summary>How long it waits before it first rises.</summary>
    [DataField]
    public TimeSpan FirstRise = TimeSpan.FromMinutes(60);

    /// <summary>How long it waits after that, how much less for each fallen primary anchor, and the least it waits.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(75);

    [DataField]
    public TimeSpan WaitPerFallen = TimeSpan.FromMinutes(8);

    [DataField]
    public TimeSpan WaitLeast = TimeSpan.FromMinutes(27);

    /// <summary>How long it stays up, how much more for each fallen anchor and for full pews, and the most it stays.</summary>
    [DataField]
    public TimeSpan Stay = TimeSpan.FromMinutes(30);

    [DataField]
    public TimeSpan StayPerFallen = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan StayForPews = TimeSpan.FromMinutes(10);

    [DataField]
    public TimeSpan StayMost = TimeSpan.FromMinutes(70);

    /// <summary>The bells struck before it arrives, one to a breath.</summary>
    [DataField]
    public int Bells = 4;

    /// <summary>How long before it goes everyone is told.</summary>
    [DataField]
    public TimeSpan SinkWarning = TimeSpan.FromMinutes(5);

    /// <summary>How long it has left once a Keystone raises an anchor while it is up.</summary>
    [DataField]
    public TimeSpan KeystoneLeaves = TimeSpan.FromMinutes(2);

    /// <summary>How long it waits when there was nowhere for it to rise.</summary>
    [DataField]
    public TimeSpan SkipWait = TimeSpan.FromMinutes(10);

    /// <summary>How far from the sector's centre it may rise, in metres.</summary>
    [DataField]
    public float RiseNearest = 20000f;

    [DataField]
    public float RiseFarthest = 34000f;

    /// <summary>How far it keeps from other worlds, from stations, from any grid, and from the rifts.</summary>
    [DataField]
    public float FromWorlds = 6000f;

    [DataField]
    public float FromStations = 5000f;

    [DataField]
    public float FromGrids = 2000f;

    [DataField]
    public float FromRifts = 5000f;

    /// <summary>Deaths this near one another count as one place, which it rises nearest to.</summary>
    [DataField]
    public float DeathsTogether = 3000f;

    /// <summary>How long the dead of its own people lie where nobody sees them, with what fell from them and what was spilt, and the most of them that do.</summary>
    [DataField]
    public TimeSpan DeadLie = TimeSpan.FromMinutes(8);

    [DataField]
    public int MostDead = 60;

    /// <summary>How long one who got up from them walks about with no visitor near.</summary>
    [DataField]
    public TimeSpan RisenRoam = TimeSpan.FromMinutes(2);

    /// <summary>The share of crash starts that come down on it and not where they were to.</summary>
    [DataField]
    public float CrashStarts = 0.02f;

    /// <summary>
    /// What the five of a squad of beadles have on and carry: the one with the lantern, the one with a long weapon, the one with a heavy one, and the two
    /// with guns. Each list is dealt out over the squads, so all that is in it comes up before any of it does again.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> Lanterns = new();

    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> LongArms = new();

    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> HeavyArms = new();

    /// <summary>Two at least, or the two of a squad would be alike.</summary>
    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> Guns = new();
}
