using Content.Shared.Eui;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AsfWatch;

/// <summary>Orders address a station ledger by its current revision and opaque row numbers.</summary>
[Serializable, NetSerializable]
public enum WGWatchOrder : byte
{
    Browse, TakeWatch, StandDown, Relieve, Offer, Accept, Withdraw,
    File, Add, Arrange, Board, Cancel, Missing, Sighted, Home, Dock, Report, Close, Sign, Fix,
}

/// <summary>Only the desk session supplies the officer and station.</summary>
[Serializable, NetSerializable]
public sealed class WGWatchRequest : EuiMessageBase
{
    public WGWatchOrder Order;
    public int Revision;
    public int Id;
    public int To;
    public string Text = "";
    public string Names = "";
    public int Page;
    public int CrewPage;
}

/// <summary>A single passage, including docked ships that still have someone outstanding.</summary>
[Serializable, NetSerializable]
public sealed class WGWatchPassage
{
    public int Id;
    public string Ship = "";
    public int Count;
    public int Missing;
    public bool Docked;
    public string Report = "";
}

/// <summary>The latest account of a traveller follows them between ships.</summary>
[Serializable, NetSerializable]
public sealed class WGWatchLamp
{
    public int Id;
    public string Name = "";
    public bool Missing;
    public int LiftId;
    public string Lift = "";
    public string From = "";
    public string Last = "";
}

/// <summary>A signed, chronological entry in the station's watch book.</summary>
[Serializable, NetSerializable]
public sealed class WGWatchEntry
{
    public string Time = "";
    public string Author = "";
    public string Kind = "";
    public string Detail = "";
}

/// <summary>A private view sent only to the applicant, duty holder or Envoy at the console.</summary>
[Serializable, NetSerializable]
public sealed class WGWatchState : EuiStateBase
{
    public const int ShipsPerPage = 7;
    public const int PeoplePerPage = 6;
    public int Revision;
    public string Holder = "";
    public bool CanClaim;
    public bool OnWatch;
    public bool AllHome;
#if DEBUG
    public bool Exercise;
#endif
    public bool Envoy;
    public bool Invited;
    public bool CanEdit;
    public string Offer = "";
    public string Notice = "";
    public int Outstanding;
    public int Missing;
    public int Page;
    public int Pages;
    public int CrewPage;
    public int CrewPages;
    public string Query = "";
    public WGWatchPassage? Current;
    public WGWatchPassage[] Ships = Array.Empty<WGWatchPassage>();
    public WGWatchLamp[] People = Array.Empty<WGWatchLamp>();
    public NetEntity Desk;
    public string Writer = "";
    public int PassageCount;
    public WGWatchEntry[] Journal = Array.Empty<WGWatchEntry>();
    public Dictionary<int, string> Candidates = new();
}

#if DEBUG
/// <summary>Only the opt-in local exercise uses these switches.</summary>
[CVarDefs]
public sealed class WGWatchCVars
{
    public static readonly CVarDef<bool> Exercise = CVarDef.Create("wg.watch.exercise", false, CVar.SERVERONLY);
    public static readonly CVarDef<bool> Capture = CVarDef.Create("wg.watch.capture", false, CVar.CLIENTONLY);
}
#endif
