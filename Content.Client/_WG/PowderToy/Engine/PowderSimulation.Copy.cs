using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

public sealed partial class PowderSimulation
{
    /// <summary>
    /// Copies everything the renderer looks at, so that one tick can be drawn while the next is running. The copy can't
    /// be run on from.
    /// </summary>
    public void CopyForDrawing(PowderSimulation from)
    {
        Array.Copy(from.Parts, Parts, from.Active);
        Array.Copy(from.Map, Map, Map.Length);
        Array.Copy(from.Photons, Photons, Photons.Length);
        Array.Copy(from.Walls, Walls, CellCount);
        Array.Copy(from.WallPower, WallPower, CellCount);
        Array.Copy(from.GravityX, GravityX, CellCount);
        Array.Copy(from.GravityY, GravityY, CellCount);
        Air.CopyFrom(from.Air);
        Player.CopyFrom(from.Player);
        Player2.CopyFrom(from.Player2);
        for (var i = 0; i < Fighters.Length; i++)
        {
            Fighters[i].CopyFrom(from.Fighters[i]);
        }

        Active = from.Active;
        ParticleCount = from.ParticleCount;
        EdgeMode = from.EdgeMode;
        CurrentTick = from.CurrentTick;
        EmpDecor = from.EmpDecor;
        AmbientHeat = from.AmbientHeat;
        NewtonianGravity = from.NewtonianGravity;
    }
}
