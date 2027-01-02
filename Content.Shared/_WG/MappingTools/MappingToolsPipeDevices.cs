namespace Content.Shared._WG.MappingTools;

/// <summary>One version of an atmos device: the Fluent key of its name in the Variant menu, and its prototype.</summary>
public readonly record struct MappingPipeDeviceVariant(string Name, string Id);

/// <summary>
/// The atmos devices Pipe mode's device box places, by their primary-layer prototype, and the variants of each.
/// The server places nothing else through a device request; other layers come from each prototype's own layer data.
/// </summary>
public static class MappingToolsPipeDevices
{
    public static readonly string[] Ids =
    {
        "GasVentPump",
        "GasPassiveVent",
        "GasVentScrubber",
        "GasDualPortVentPump",
        "GasPort",
        "GasOutletInjector",
        "GasPressurePump",
        "GasVolumePump",
        "GasPassiveGate",
        "GasPressureRegulator",
        "GasValve",
        "SignalControlledValve",
        "PressureControlledValve",
        "GasFilter",
        "GasFilterFlipped",
        "GasMixer",
        "GasMixerFlipped",
        "GasThermoMachineHeater",
        "GasThermoMachineFreezer",
        "HeatExchanger",
        "HeatExchangerBend",
        "GasPipeSensor",
        "GasPipeHalf",
    };

    private const string Prefix = "wg-mapping-pipe-variant-";

    /// <summary>The other versions of a device, by its id in <see cref="Ids"/>.</summary>
    private static readonly Dictionary<string, MappingPipeDeviceVariant[]> Others = new()
    {
        ["GasVentPump"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "vox", "GasVentPumpVox"),
            new(Prefix + "cold-room", "GasVentPumpFreezer"),
        },
        ["GasVentScrubber"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "vox", "GasVentScrubberVox"),
            new(Prefix + "cold-room", "GasVentScrubberFreezer"),
        },
        ["GasPressurePump"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasPressurePumpOn"),
            new(Prefix + "on-max", "GasPressurePumpOnMax"),
        },
        ["GasVolumePump"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasVolumePumpOn"),
        },
        ["GasValve"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "closed", "WGGasValveClosed"),
        },
        ["SignalControlledValve"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "closed", "WGSignalControlledValveClosed"),
        },
        ["GasFilter"] = Filters(string.Empty),
        ["GasFilterFlipped"] = Filters("Flipped"),
        ["GasMixer"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasMixerOn"),
            new(Prefix + "on-air", "WGGasMixerAirOn"),
        },
        ["GasMixerFlipped"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasMixerOnFlipped"),
            new(Prefix + "on-air", "WGGasMixerAirOnFlipped"),
        },
        ["GasThermoMachineHeater"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasThermoMachineHeaterEnabled"),
        },
        ["GasThermoMachineFreezer"] = new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasThermoMachineFreezerEnabled"),
        },
    };

    /// <summary>Whether a prototype id is one of the devices or a variant of one.</summary>
    public static bool Contains(string? id)
    {
        return DeviceOf(id) != null;
    }

    /// <summary>The device in <see cref="Ids"/> a prototype is or is a variant of; null for anything else.</summary>
    public static string? DeviceOf(string? id)
    {
        if (id == null)
            return null;

        if (Array.IndexOf(Ids, id) >= 0)
            return id;

        foreach (var (device, variants) in Others)
        {
            foreach (var variant in variants)
            {
                if (variant.Id == id)
                    return device;
            }
        }

        return null;
    }

    /// <summary>Every version of a device, the standard one first; empty for an id outside <see cref="Ids"/>.</summary>
    public static List<MappingPipeDeviceVariant> VariantsOf(string device)
    {
        var all = new List<MappingPipeDeviceVariant>();
        if (Array.IndexOf(Ids, device) < 0)
            return all;

        all.Add(new MappingPipeDeviceVariant(Prefix + "standard", device));
        if (Others.TryGetValue(device, out var others))
            all.AddRange(others);

        return all;
    }

    private static MappingPipeDeviceVariant[] Filters(string end)
    {
        return new MappingPipeDeviceVariant[]
        {
            new(Prefix + "on", "GasFilterOn" + end),
            new(Prefix + "on-oxygen", "GasFilterOxygenOn" + end),
            new(Prefix + "on-nitrogen", "GasFilterNitrogenOn" + end),
            new(Prefix + "on-carbon-dioxide", "WGGasFilterCarbonDioxideOn" + end),
            new(Prefix + "on-plasma", "WGGasFilterPlasmaOn" + end),
            new(Prefix + "on-tritium", "WGGasFilterTritiumOn" + end),
            new(Prefix + "on-water-vapor", "WGGasFilterWaterVaporOn" + end),
            new(Prefix + "on-nitrous-oxide", "WGGasFilterNitrousOxideOn" + end),
        };
    }
}
