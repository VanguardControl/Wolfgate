using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Response;

/// <summary>Console commands for Esper staff tools.</summary>
public static class WGFieldResponseCommands
{
    public const string Panel = "wg_esperpanel";
}

/// <summary>A toggle on the Esper panel.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseSwitch : byte
{
    /// <summary>Whether psionics works at all.</summary>
    Enabled,

    /// <summary>Enable automatic responses.</summary>
    Autonomy,

    /// <summary>Whether ship-scale powers are allowed, or swapped for their safer variants.</summary>
    ShipScale,

    /// <summary>Whether the Undercurrent page exists.</summary>
    Undercurrent,

    /// <summary>Whether psions earn experience by themselves.</summary>
    Progression,

    /// <summary>Enable automatic offers to eligible players.</summary>
    Offers,
}

/// <summary>Something a storyteller does to one player from the panel.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseAct : byte
{
    /// <summary>Makes them a psion at the rank in Number, or changes a psion's rank.</summary>
    SetRank,
    /// <summary>Sets the primary discipline to Text.</summary>
    SetPrimary,
    /// <summary>Sets the secondary discipline to Text.</summary>
    SetSecondary,
    Remove,
    /// <summary>Sets Holds to Number.</summary>
    SetHolds,
    /// <summary>Sets attention to Number without answering it.</summary>
    SetAttention,
    /// <summary>Adds Number experience.</summary>
    GrantExperience,
    /// <summary>Grants the Keystone in Text.</summary>
    GrantKeystone,
    RevokeKeystone,
    /// <summary>Takes the Undercurrent page away (Number above 0) or gives it back.</summary>
    BarUndercurrent,
    /// <summary>Appoints them Astral (Number above 0) or ends it.</summary>
    SetAstral,
    Headache,
    Nosebleed,
    /// <summary>One line from Text or the current pool.</summary>
    Whisper,
    /// <summary>A personal vision, with optional Text.</summary>
    Eyes,
    BeSilent,
    /// <summary>The Stilling, for Number minutes.</summary>
    Still,
    Release,
    /// <summary>Full Focus now, a longer Stilling afterwards.</summary>
    Boost,
    /// <summary>Offers latency to someone who is not a psion.</summary>
    Offer,
}

/// <summary>What a storyteller tells the anomaly to do, on the map they are on.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseAnomalyOrder : byte
{
    /// <summary>Brings it to where the storyteller is, to stay.</summary>
    Summon,

    /// <summary>Lets it wander again.</summary>
    Release,
    Dismiss,

    /// <summary>Has it go by underneath the shrine nearest the storyteller, and on its way.</summary>
    Under,
}

/// <summary>One player as the panel lists them.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponsePlayerEntry
{
    public NetEntity Entity;
    public string Name = string.Empty;
    public string Player = string.Empty;
    public bool Psion;

    public int Rank;
    public string? Primary;
    public string? Secondary;
    public int Holds;
    public int Capacity;
    public int Debt;
    public float Attention;
    public int Rung;
    public int BloodPaid;

    /// <summary>Seconds of the Stilling left; 0 when the field is open to them.</summary>
    public float Stilled;
    public float Field;
    public WGPsionicQuiet Quiet;
    public int? AmbientInterference;
    public float Experience;
    public float Needed;
    public bool TrialReady;
    public bool Chrome;
    public bool UndercurrentBarred;
    public bool Astral;
    public List<string> Keystones = new();

    /// <summary>Time spent in company this round, which is what the offer uses.</summary>
    public float Company;

    /// <summary>Whether the player is eligible for an offer.</summary>
    public bool Fits;
}

/// <summary>A discipline or Keystone the panel can name.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseNamedEntry(string id, string name, bool on)
{
    public readonly string Id = id;
    public readonly string Name = name;

    /// <summary>For a Keystone: whether it is currently enabled.</summary>
    public readonly bool On = on;
}

/// <summary>A setting on the panel, keyed by cvar.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseVariableEntry(string cVar, float value, float standard)
{
    public readonly string CVar = cVar;
    public readonly float Value = value;
    public readonly float Standard = standard;
}

/// <summary>Everything the Esper panel shows.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseEuiState : EuiStateBase
{
    public Dictionary<WGFieldResponseSwitch, bool> Switches = new();
    public List<WGFieldResponseVariableEntry> Variables = new();
    public List<WGFieldResponseNamedEntry> Disciplines = new();
    public List<WGFieldResponseNamedEntry> Keystones = new();
    public List<WGFieldResponsePlayerEntry> Players = new();

    /// <summary>Where the anomaly is on the storyteller's map, already localized.</summary>
    public string Anomaly = string.Empty;

    /// <summary>What the last thing done from this panel came to, already localized.</summary>
    public string? Status;
    public bool Error;
}

[Serializable, NetSerializable]
public sealed class WGFieldResponseSwitchMessage(WGFieldResponseSwitch which, bool on) : EuiMessageBase
{
    public readonly WGFieldResponseSwitch Which = which;
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class WGFieldResponseVariableMessage(string cVar, float value) : EuiMessageBase
{
    public readonly string CVar = cVar;
    public readonly float Value = value;
}

[Serializable, NetSerializable]
public sealed class WGFieldResponseKeystoneMessage(string keystone, bool allowed) : EuiMessageBase
{
    public readonly string Keystone = keystone;
    public readonly bool Allowed = allowed;
}

/// <summary>Does one thing to one player.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseActMessage(NetEntity target, WGFieldResponseAct act, float number, string text) : EuiMessageBase
{
    public readonly NetEntity Target = target;
    public readonly WGFieldResponseAct Act = act;
    public readonly float Number = number;
    public readonly string Text = text;
}

/// <summary>Send an announcement.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseAnnounceMessage(WGFieldResponseVoiceMode mode, string sender, string title, string body, bool chip) : EuiMessageBase
{
    public readonly WGFieldResponseVoiceMode Mode = mode;
    public readonly string Sender = sender;
    public readonly string Title = title;
    public readonly string Body = body;
    public readonly bool Chip = chip;
}

/// <summary>Apply a global effect.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponsePresenceMessage(WGFieldResponsePresence strength, string line) : EuiMessageBase
{
    public readonly WGFieldResponsePresence Strength = strength;
    public readonly string Line = line;
}

/// <summary>The four effects the storyteller can request on the nearest sensor floor.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseFloorAct : byte
{
    Still,
    Listen,
    Enough,
    Visit,
}

/// <summary>Requests a local floor effect. The server picks the floor and supplies the words.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseFloorMessage(WGFieldResponseFloorAct act) : EuiMessageBase
{
    public readonly WGFieldResponseFloorAct Act = act;
}

/// <summary>Orders the anomaly about.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseAnomalyMessage(WGFieldResponseAnomalyOrder order) : EuiMessageBase
{
    public readonly WGFieldResponseAnomalyOrder Order = order;
}

/// <summary>Asks for the state again.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseRefreshMessage : EuiMessageBase;

/// <summary>One player's reply to an offer.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseOfferAnswerMessage(bool accepted) : EuiMessageBase
{
    public readonly bool Accepted = accepted;
}
