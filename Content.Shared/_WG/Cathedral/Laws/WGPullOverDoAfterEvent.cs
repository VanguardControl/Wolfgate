using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>Somebody has pulled at a statue for as long as it takes to have it over.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPullOverDoAfterEvent : SimpleDoAfterEvent;
