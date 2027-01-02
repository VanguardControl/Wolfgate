using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Actions;
using Robust.Client.Graphics;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>One cell of the wheel as it is shown: where it is, the power in it and the action behind that power.</summary>
public sealed class WGPsionicWheelCell
{
    public WGPsionicWheelRing Ring;
    public int Index;
    public (int Q, int R) Axial;

    /// <summary>None in an inner cell the psion has not earned yet.</summary>
    public WGPsionicPowerPrototype? Power;

    /// <summary>The action the hotbar would use for this power, if the client has it yet.</summary>
    public EntityUid? Action;

    public BaseActionComponent? ActionComp;
    public Texture? Icon;
    public Texture? IconOn;
}

/// <summary>Everything the wheel shows, as <see cref="WGPsionicWheelSystem"/> last worked it out.</summary>
public sealed class WGPsionicWheelView
{
    public WGPsionComponent? Psion;
    public WGPsionicWheelPage Page;

    /// <summary>Whether the psion has anything for the Undercurrent page, which is what shows the switch.</summary>
    public bool HasUndercurrent;

    /// <summary>False while psionics is switched off for the whole server.</summary>
    public bool Enabled = true;

    /// <summary>Somebody carries the psion, and nothing answers.</summary>
    public bool Carried;

    /// <summary>Whether they carry heat that Thermal Exchange puts down for nothing.</summary>
    public bool HasHeat;

    /// <summary>What Slam costs on whoever they are lifting, or null if they lift nobody.</summary>
    public int? SlamPrice;

    /// <summary>Reduced motion: nothing moves, and the pages change at once.</summary>
    public bool ReducedMotion;

    /// <summary>Powers of this page the wheel had no cell for.</summary>
    public int Hidden;

    /// <summary>The game's time, which cooldowns and the Stilling are counted in.</summary>
    public TimeSpan Now;

    public readonly List<WGPsionicWheelCell> Cells = new();

    public WGPsionicWheelCell? Find(WGPsionicWheelRing ring, int index)
    {
        foreach (var cell in Cells)
        {
            if (cell.Ring == ring && cell.Index == index)
                return cell;
        }

        return null;
    }

    /// <summary>The cell a power sits in on the page being shown.</summary>
    public WGPsionicWheelCell? Find(string power)
    {
        foreach (var cell in Cells)
        {
            if (cell.Power?.ID == power)
                return cell;
        }

        return null;
    }

    /// <summary>Whether the psion has been shut out: by Stilling, by burnout, or because somebody carries them.</summary>
    public bool Shut => Psion is { } psion && (Carried || psion.BurnoutRemaining > 0f || psion.StilledUntil > Now);

    /// <summary>How a cell's power would be paid for right now.</summary>
    public WGPsionicWheelPay Pay(WGPsionicPowerPrototype power, out int total, out int borrowed)
    {
        total = power.Cost;
        borrowed = 0;
        if (Psion is not { } psion)
            return WGPsionicWheelPay.Short;

        return WGPsionicWheelLayout.Pay(Cost(power), power.SpendsAll, psion.Holds, psion.Debt,
            psion.OverdrawArmed && WGEsperInterference.CanBorrow(psion.Interference),
            WGPsionicWheelLayout.AssumedOverdraw, out total, out borrowed);
    }

    /// <summary>A power's price here and now, with what interference adds to it.</summary>
    public int Cost(WGPsionicPowerPrototype power)
    {
        if (HasHeat && power.ID == WGPsionics.Exchange)
            return 0;

        var price = power.ID == WGPsionics.Slam && SlamPrice is { } rest ? rest : power.Cost;
        return price + WGEsperInterference.ExtraCost(Psion?.Interference ?? WGEsperInterferenceLevel.Off, power);
    }

    /// <summary>Whether interference shuts this power out where the psion stands.</summary>
    public bool Jammed(WGPsionicPowerPrototype power)
    {
        return Psion is { } psion && !WGEsperInterference.Allows(psion.Interference, power);
    }

    /// <summary>Whether choosing a cell would do anything at the moment.</summary>
    public bool Usable(WGPsionicWheelCell cell)
    {
        if (cell.Power is not { } power || Psion is not { } psion || !Enabled || Carried)
            return false;

        if (cell.ActionComp is { Enabled: false } || Jammed(power))
            return false;

        return Pay(power, out _, out _) != WGPsionicWheelPay.Short;
    }
}
