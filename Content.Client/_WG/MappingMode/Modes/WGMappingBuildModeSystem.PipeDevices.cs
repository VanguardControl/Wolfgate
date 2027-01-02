using Content.Shared._WG.MappingTools;
using Content.Shared.Atmos;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.MappingMode.Modes;

public sealed partial class WGMappingBuildModeSystem
{
    /// <summary>The variant last picked for each device, by its id in <see cref="MappingToolsPipeDevices.Ids"/>.</summary>
    private readonly Dictionary<string, string> _pipeVariants = new();

    /// <summary>
    /// The atmos device Pipe mode places on a left click, one of <see cref="MappingToolsPipeDevices.Ids"/> or a
    /// variant of one; null to draw paths.
    /// </summary>
    public string? PipeDevice { get; private set; }

    /// <summary>Whether a left click in Pipe mode moves a placed device to the chosen layer and paints it.</summary>
    public bool PipeChanging { get; private set; }

    /// <summary>The side a lone half opens to and a device's first port faces, when nothing around them decides.</summary>
    public PipeDirection PipeFacing { get; private set; } = PipeDirection.North;

    /// <summary>Arms a device or variant for Pipe mode's left click, or goes back to drawing paths with null.</summary>
    public void SetPipeDevice(string? id)
    {
        if (id != null)
        {
            if (MappingToolsPipeDevices.DeviceOf(id) is not { } device)
                return;

            _pipeVariants[device] = id;
        }

        if (PipeDevice == id)
            return;

        PipeDevice = id;
        if (id != null)
        {
            SetPipePainting(false);
            SetPipeChanging(false);
        }

        SettingsChanged?.Invoke();
    }

    /// <summary>Arms a device with the variant last picked for it.</summary>
    public void ArmPipeDevice(string device)
    {
        SetPipeDevice(_pipeVariants.GetValueOrDefault(device, device));
    }

    /// <summary>Starts or stops changing placed devices with Pipe mode's left click.</summary>
    public void SetPipeChanging(bool changing)
    {
        if (PipeChanging == changing)
            return;

        PipeChanging = changing;
        if (changing)
        {
            PipeDevice = null;
            SetPipePainting(false);
        }

        SettingsChanged?.Invoke();
    }

    /// <summary>A device's name, with its suffix when it has one.</summary>
    public string PipeDeviceName(string id)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype))
            return id;

        return prototype.EditorSuffix is { Length: > 0 } suffix
            ? Loc.GetString("wg-mapping-screen-pipe-device-tooltip-suffix", ("name", prototype.Name), ("suffix", suffix))
            : prototype.Name;
    }

    /// <summary>Turns <see cref="PipeFacing"/> by quarter turns, clockwise for positive steps.</summary>
    public void RotatePipeFacing(int steps)
    {
        var index = Array.IndexOf(MappingToolsPipes.Sides, PipeFacing);
        var count = MappingToolsPipes.Sides.Length;
        PipeFacing = MappingToolsPipes.Sides[((Math.Max(index, 0) + steps) % count + count) % count];
        SettingsChanged?.Invoke();
    }

    /// <summary>The facing's name for the readout and Properties.</summary>
    public string PipeFacingName()
    {
        return Loc.GetString($"wg-mapping-screen-pipe-facing-{PipeFacing.ToString().ToLowerInvariant()}");
    }
}
