#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server.Database;
using Content.Shared._WG.Psionics;
using Content.Shared.Examine;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Coherency belongs to two characters: it grows from care, has a limit, helps them near each other and is kept.</summary>
[TestFixture]
[TestOf(typeof(WGCoherencySystem))]
public sealed class WGCoherencyTest
{
    private static async Task<(NetUserId User, int Profile)> NewCharacter(IServerDbManager db)
    {
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        return (user, (await db.GetProfileIdsAsync(user.UserId))[0]);
    }

    [Test]
    public async Task ABondGrowsFromCareAndIsKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var db = server.ResolveDependency<IServerDbManager>();
        var bonds = server.System<WGCoherencySystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var persistence = server.System<WGPsionicPersistenceSystem>();
        var handler = await NewCharacter(db);
        var esper = await NewCharacter(db);
        var third = await NewCharacter(db);
        EntityUid carer = default, psion = default, stranger = default, nobody = default;

        await server.WaitAssertion(() =>
        {
            carer = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            psion = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            stranger = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            nobody = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            psionics.MakePsion(psion, 3, "WGPsionicStasis", "WGPsionicEcho");
            persistence.SetCharacter(carer, handler.Profile);
            persistence.SetCharacter(psion, esper.Profile);
            persistence.SetCharacter(stranger, third.Profile);
        });

        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(bonds.Near(psion), Is.EqualTo(1f), "standing together was worth something.");
            Assert.That(bonds.Care(carer, stranger), Is.False, "two people who aren't Espers have Coherency.");
            Assert.That(bonds.Care(nobody, psion), Is.False, "a body that is nobody's character has Coherency.");
            Assert.That(bonds.Care(carer, psion), "care taught them nothing.");
            Assert.That(bonds.Strength(psion, carer), Is.EqualTo(2f), "a bond isn't the same from both sides.");
            Assert.That(bonds.Care(carer, psion), Is.False, "the same pair gained twice at once.");

            Assert.That(bonds.Set(carer, psion, 100f));
            Assert.That(bonds.Factor(carer, psion), Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(bonds.Near(psion), Is.EqualTo(1.2f).Within(0.001f), "a partner beside them helps nobody.");
            Assert.That(bonds.Factor(stranger, psion), Is.EqualTo(1f));

            string Look(EntityUid from)
            {
                return server.System<ExamineSystemShared>().GetExamineText(psion, from).ToString();
            }

            var line = server.ResolveDependency<ILocalizationManager>().GetString("wg-psionics-coherency-examine-4").Split(']')[1].Split('[')[0];
            Assert.That(Look(carer), Does.Contain(line));
            Assert.That(Look(stranger), Does.Not.Contain(line), "somebody else can see it.");

            server.System<SharedTransformSystem>().SetCoordinates(carer, new EntityCoordinates(map.MapUid, new Vector2(40f, 0f)));
            Assert.That(bonds.Near(psion), Is.EqualTo(1f), "it reaches across the map.");
        });

        Task? write = null;
        await server.WaitPost(() => write = bonds.SaveAll());
        await write!;
        var rows = await db.GetPsionBondsAsync(handler.Profile);
        Assert.That(rows.Select(r => (r.FirstId, r.SecondId, r.Strength)),
            Is.EqualTo(new[] { (Math.Min(handler.Profile, esper.Profile), Math.Max(handler.Profile, esper.Profile), 100f) }));
        Assert.That(await db.SavePsionBondAsync(new WolfgatePsionBond { FirstId = esper.Profile, SecondId = int.MaxValue - 7 }), Is.False,
            "a bond with a character that doesn't exist was written.");

        // Gone with either of them.
        await db.SaveCharacterSlotAsync(handler.User, null, 0);
        Assert.That(await db.GetPsionBondsAsync(esper.Profile), Is.Empty);

        await server.WaitPost(() =>
        {
            foreach (var uid in new[] { carer, psion, stranger, nobody })
            {
                server.EntMan.DeleteEntity(uid);
            }
        });
        await pair.CleanReturnAsync();
    }
}
