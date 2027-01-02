using Content.Shared._WG.Psionics;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Manifest;

/// <summary>First entry is the initial shape. Later groups are additive at higher Kinesis depths.</summary>
public sealed partial class WGPsionicManifest : WGPsionicEffect
{
    [DataField(required: true)]
    public List<EntProtoId> Tools = new();

    [DataField]
    public List<EntProtoId> DepthTwo = new();

    [DataField]
    public List<EntProtoId> DepthThree = new();

    public override bool Cast(WGPsionicCastArgs args)
    {
        return args.EntMan.System<WGManifestSystem>().Begin(args, this);
    }
}
