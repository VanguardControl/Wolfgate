using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Where something is that hangs before your eyes, however they are turned.</summary>
public static class WGEyeFrame
{
    /// <summary>From tiles about the middle of the screen to the world.</summary>
    public static Matrix3x2 Of(IEye eye)
    {
        return Matrix3Helpers.CreateTransform(eye.Position.Position + eye.Offset, -eye.Rotation);
    }
}
