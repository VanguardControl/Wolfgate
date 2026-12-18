#nullable enable
using System.Numerics;
using System.Reflection;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipCombat;

/// <summary>A wall that outlasts a ship collision shields what is behind it, and one that breaks doesn't (reports 2341 and 2357).</summary>
[TestFixture]
[TestOf(typeof(ShuttleSystem))]
public sealed class WGImpactWallShieldTest
{
    private const string Wall = "WGTestImpactWall";
    private const string WeakWall = "WGTestImpactWallWeak";

    /// <summary>The impact lands on this tile, pushing the hull down, toward lower Y.</summary>
    private static readonly Vector2i Contact = new(3, 6);

    private static readonly Vector2i Between = new(3, 5);
    private static readonly Vector2i Behind = new(3, 3);

    // No damage modifiers, so the damage taken is the energy that arrived.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestImpactWall
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,0.5""
        mask:
        - FullTileMask
        layer:
        - WallLayer
  - type: Damageable
    damageContainer: StructuralInorganic

- type: entity
  parent: WGTestImpactWall
  id: WGTestImpactWallWeak
  components:
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 1
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]
";

    [TestCase(null, false)]
    [TestCase(Wall, true)]
    [TestCase(WeakWall, false)]
    public async Task StandingWallShieldsWhatIsBehindIt(string? between, bool shielded)
    {
        const float energy = 1e7f;
        const float radius = 4f;

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var tileBreak = server.CfgMan.GetCVar(CCVars.TileBreakEnergyMultiplier);

        await server.WaitPost(() =>
        {
            // The floor stays, so the hull doesn't come apart under the parts being measured.
            server.CfgMan.SetCVar(CCVars.TileBreakEnergyMultiplier, 1e12f);
            Drydock.DrydockTest.SetFloor(pair, grid, 7);
        });

        try
        {
            await server.WaitAssertion(() =>
            {
                var victim = Drydock.DrydockTest.SpawnAnchored(pair, grid, Wall, Behind);
                if (between != null)
                    Drydock.DrydockTest.SpawnAnchored(pair, grid, between, Between);

                var process = typeof(ShuttleSystem).GetMethod("ProcessImpactZone", BindingFlags.Instance | BindingFlags.NonPublic)!;
                process.Invoke(server.System<ShuttleSystem>(),
                    new object[] { grid, em.GetComponent<MapGridComponent>(grid), Contact, energy, new Vector2(0f, -1f), radius });

                var falloff = 1f - (Contact - Behind).Length / (radius + 1f);
                var full = energy * falloff * server.CfgMan.GetCVar(CCVars.ImpactDamageMultiplier)
                    * (1f + server.CfgMan.GetCVar(CCVars.ImpactStructuralDamage));
                var expected = shielded ? full * server.CfgMan.GetCVar(ShipCombatCVars.ImpactWallShare) : full;
                Assert.That(em.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.EqualTo(expected).Within(0.1f));
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.TileBreakEnergyMultiplier, tileBreak));
        }

        await pair.CleanReturnAsync();
    }
}
