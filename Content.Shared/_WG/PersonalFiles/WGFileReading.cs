using Robust.Shared.Serialization;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>What a part of a file opens to. From nothing to everything, so the higher of two counts.</summary>
[Serializable, NetSerializable]
public enum WGFileReading : byte
{
    No = 0,

    /// <summary>The charges in it, without anything its player wrote.</summary>
    ChargesOnly = 1,

    /// <summary>All of it, once the person it is about agrees to it on their screen.</summary>
    Ask = 2,
    Yes = 3,
}

/// <summary>What somebody is to a file.</summary>
[Serializable, NetSerializable]
public enum WGFileRole : byte
{
    /// <summary>Anybody without a claim, officers and doctors of other sides included.</summary>
    Stranger,
    Doctor,
    Officer,
    Head,

    /// <summary>A head who can pardon, on the files of the other sides: the Overseer.</summary>
    Pardoner,

    /// <summary>An officer of a player company, on its members.</summary>
    CompanyOfficer,

    /// <summary>A ship AI, on the files of its ship's side.</summary>
    ShipAi,
    CyborgDoctor,
    Chaplain,

    /// <summary>A mentor through mentor tools.</summary>
    Mentor,
    Ghost,
}

/// <summary>
/// Who may read what: the one table behind the terminals, the PDA, the mentor tools, ghosts and the preview in the creator. The
/// Private part opens to nobody.
/// </summary>
public static class WGFileReaders
{
    public static WGFileReading Reading(WGFileRole role, WGFileKind kind)
    {
        var (personnel, medical, security) = role switch
        {
            WGFileRole.Doctor or WGFileRole.CyborgDoctor => (WGFileReading.No, WGFileReading.Yes, WGFileReading.No),
            WGFileRole.Officer or WGFileRole.Head => (WGFileReading.Yes, WGFileReading.No, WGFileReading.Yes),
            WGFileRole.Pardoner => (WGFileReading.No, WGFileReading.No, WGFileReading.ChargesOnly),
            WGFileRole.CompanyOfficer or WGFileRole.Chaplain => (WGFileReading.Ask, WGFileReading.No, WGFileReading.No),
            WGFileRole.ShipAi or WGFileRole.Mentor or WGFileRole.Ghost => (WGFileReading.Yes, WGFileReading.Yes, WGFileReading.Yes),
            _ => (WGFileReading.No, WGFileReading.No, WGFileReading.No),
        };

        return kind switch
        {
            WGFileKind.Personnel => personnel,
            WGFileKind.Medical => medical,
            WGFileKind.Security => security,
            _ => WGFileReading.No,
        };
    }

    /// <summary>The most that any of the roles opens.</summary>
    public static WGFileReading Reading(IEnumerable<WGFileRole> roles, WGFileKind kind)
    {
        var most = WGFileReading.No;
        foreach (var role in roles)
        {
            var reading = Reading(role, kind);
            if (reading > most)
                most = reading;
        }

        return most;
    }

    /// <summary>Whether a role may write entries where it may read. Ghosts and mentors only look.</summary>
    public static bool Writes(WGFileRole role)
    {
        return role is WGFileRole.Doctor or WGFileRole.Officer or WGFileRole.Head or WGFileRole.ShipAi or WGFileRole.CyborgDoctor;
    }
}
