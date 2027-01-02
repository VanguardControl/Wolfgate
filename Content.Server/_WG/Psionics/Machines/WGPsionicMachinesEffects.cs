using Content.Server._WG.Psionics.Hooks;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>Snuff: one powered thing goes dead.</summary>
public sealed partial class WGPsionicSnuffMachine : WGPsionicEffect
{
    [DataField]
    public float Seconds = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is { } target && target != args.User
            && args.EntMan.System<WGPsionicMachinesSystem>().Kill(target, args.Seconds(Seconds)))
            return true;

        args.Refusal = Loc.GetString("wg-psionics-machines-nothing-powered");
        return false;
    }
}

/// <summary>Rouse: one dead machine wakes, and runs on the psion.</summary>
public sealed partial class WGPsionicRouseMachine : WGPsionicEffect
{
    [DataField]
    public float Seconds = 30f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicRouseSystem>().Rouse(args.User, target, args.Seconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Override: one door, switch or console, worked from across the room.</summary>
public sealed partial class WGPsionicWorkMachine : WGPsionicEffect
{
    /// <summary>How far from a console they can go before its window closes, in tiles.</summary>
    [DataField]
    public float Range = 12f;

    /// <summary>What counts as a console: its window opens from afar. Other machines want a hand on them.</summary>
    [DataField]
    public EntityWhitelist Consoles = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var ok = args.EntMan.System<WGPsionicOverrideSystem>().Work(args.User, target, Range, Consoles, out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

/// <summary>Jam: every gun near a spot refuses to fire.</summary>
public sealed partial class WGPsionicJamGuns : WGPsionicEffect
{
    [DataField]
    public float Seconds = 4f;

    /// <summary>How far from the spot it reaches, in tiles.</summary>
    [DataField]
    public float Radius = 4f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var entMan = args.EntMan;
        var machines = entMan.System<WGPsionicMachinesSystem>();
        var jam = entMan.System<WGPsionicJamSystem>();
        var at = entMan.System<SharedTransformSystem>().ToMapCoordinates(args.Coords);
        var guns = new HashSet<Entity<GunComponent>>();
        entMan.System<EntityLookupSystem>().GetEntitiesInRange(at, Radius, guns,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Contained);

        foreach (var gun in guns)
        {
            jam.Jam(gun, args.Seconds(Seconds), machines.IsPoweredGun(gun));
        }

        if (guns.Count > 0)
            return true;

        args.Refusal = Loc.GetString("wg-psionics-machines-no-guns");
        return false;
    }
}

/// <summary>Blackout and Dead Calm: everything powered round the psion dies.</summary>
public sealed partial class WGPsionicKillPowerAround : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    /// <summary>In tiles.</summary>
    [DataField]
    public float Radius = 7f;

    /// <summary>How long synthetics caught in it are knocked down.</summary>
    [DataField]
    public float Stagger = 2f;

    /// <summary>Leaves thrusters, gyroscopes and shields alone.</summary>
    [DataField]
    public bool SpareEngines;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var at = args.EntMan.System<SharedTransformSystem>().GetMapCoordinates(args.User);
        var killed = args.EntMan.System<WGPsionicMachinesSystem>().KillAround(at, Radius, args.Seconds(Seconds),
            TimeSpan.FromSeconds(Stagger), SpareEngines, args.User);
        if (killed > 0)
            return true;

        args.Refusal = Loc.GetString("wg-psionics-machines-nothing-near");
        return false;
    }
}

/// <summary>Dead Ship: a hand on a machine, and the whole ship the psion stands on goes dark.</summary>
public sealed partial class WGPsionicKillShipPower : WGPsionicEffect
{
    [DataField]
    public float Seconds = 20f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        var entMan = args.EntMan;
        var ships = entMan.System<WGPsionicShipHooks>();
        var machines = entMan.System<WGPsionicMachinesSystem>();
        if (args.Target is not { } target || !machines.HasPower(target))
            return Refuse(args, "wg-psionics-machines-nothing-powered");

        var grid = entMan.GetComponent<TransformComponent>(target).GridUid;
        if (grid == null || grid != entMan.GetComponent<TransformComponent>(args.User).GridUid)
            return Refuse(args, "wg-psionics-dead-ship-not-aboard");

        if (!ships.IsShip(grid.Value))
            return Refuse(args, "wg-psionics-dead-ship-not-a-ship");

        if (ships.EnginesBurning(grid.Value))
            return Refuse(args, "wg-psionics-dead-ship-burning");

        if (entMan.System<WGPsionicsSystem>().GridIsLoud(grid.Value))
            return Refuse(args, "wg-psionics-dead-ship-loud");

        machines.KillGrid(grid.Value, TimeSpan.FromSeconds(Seconds));
        return true;
    }

    private static bool Refuse(WGPsionicCastArgs args, string line)
    {
        args.Refusal = Loc.GetString(line);
        return false;
    }
}
