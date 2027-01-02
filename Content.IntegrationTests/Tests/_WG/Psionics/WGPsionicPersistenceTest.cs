#nullable enable
using System;
using System.Threading.Tasks;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Persistence;
using Content.Server.Database;
using Content.Shared._WG.Psionics;
using Content.Shared.Alert;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// A psion's record is written, read, overwritten and forgotten; a read record makes the psion it describes; and a
/// body that belongs to a saved character is written as it changes and forgotten when psionics is taken from it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicPersistenceSystem))]
public sealed class WGPsionicPersistenceTest
{
    private const string Hush = "WGPsionicHush";
    private const string Stasis = "WGPsionicStasis";

    private static async Task<int> NewCharacter(IServerDbManager db)
    {
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        return (await db.GetProfileIdsAsync(user.UserId))[0];
    }

    [Test]
    public async Task ARecordIsWrittenReadOverwrittenAndForgotten()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var profileId = await NewCharacter(db);

        Assert.That(await db.GetPsionAsync(profileId), Is.Null, "a character who was never a psion has a record.");

        var row = new WolfgatePsion
        {
            ProfileId = profileId,
            Rank = 3,
            PrimaryDiscipline = Hush,
            SecondaryDiscipline = Stasis,
            Experience = 42.5f,
            Colour = "#6FB6FFFF",
            Keystones = "WGPsionicLance",
            UndercurrentBarred = true,
            Affinity = Hush,
            Practice = "WGPsionicSeverance=2",
            Astral = true,
        };
        Assert.That(await db.SavePsionAsync(row), "a record for a real character wasn't written.");

        var read = await db.GetPsionAsync(profileId);
        Assert.That(read, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(read!.Rank, Is.EqualTo(3));
            Assert.That(read.PrimaryDiscipline, Is.EqualTo(Hush));
            Assert.That(read.SecondaryDiscipline, Is.EqualTo(Stasis));
            Assert.That(read.Experience, Is.EqualTo(42.5f));
            Assert.That(read.Colour, Is.EqualTo("#6FB6FFFF"));
            Assert.That(read.Keystones, Is.EqualTo("WGPsionicLance"));
            Assert.That(read.UndercurrentBarred);
            Assert.That(read.Affinity, Is.EqualTo(Hush));
            Assert.That(read.Practice, Is.EqualTo("WGPsionicSeverance=2"));
            Assert.That(read.Astral);
        });

        row.Rank = 4;
        row.SecondaryDiscipline = null;
        row.Experience = 0f;
        row.Keystones = "";
        row.UndercurrentBarred = false;
        row.Affinity = null;
        Assert.That(await db.SavePsionAsync(row));
        read = await db.GetPsionAsync(profileId);
        Assert.Multiple(() =>
        {
            Assert.That(read!.Rank, Is.EqualTo(4));
            Assert.That(read.SecondaryDiscipline, Is.Null);
            Assert.That(read.Experience, Is.Zero);
            Assert.That(read.Keystones, Is.Empty);
            Assert.That(read.UndercurrentBarred, Is.False);
            Assert.That(read.Affinity, Is.Null);
        });

        Assert.That(await db.SavePsionAsync(new WolfgatePsion { ProfileId = int.MaxValue - 7, Colour = "#FFFFFFFF" }), Is.False,
            "a record was written for a character that doesn't exist.");

        await db.DeletePsionAsync(profileId);
        Assert.That(await db.GetPsionAsync(profileId), Is.Null, "a forgotten record is still there.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AReadRecordMakesThePsionItDescribes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var persistence = server.System<WGPsionicPersistenceSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ent = persistence.Apply(mob, new WolfgatePsion
            {
                ProfileId = 1,
                Rank = 3,
                PrimaryDiscipline = Hush,
                SecondaryDiscipline = Stasis,
                // More than rank 4 asks for: it is kept to what the trial needs, and the trial waits again.
                Experience = 450f,
                Colour = "#FF8800FF",
                Keystones = "WGNoSuchKeystone, ",
                UndercurrentBarred = true,
                Affinity = Stasis,
                Practice = "WGPsionicStillwater=2,WGPsionicGate=1",
                Astral = true,
            })!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(ent.Comp.Rank, Is.EqualTo(3));
                Assert.That(ent.Comp.Primary?.Id, Is.EqualTo(Hush));
                Assert.That(ent.Comp.Secondary?.Id, Is.EqualTo(Stasis));
                Assert.That(ent.Comp.PrimaryDepth, Is.EqualTo(2));
                Assert.That(ent.Comp.SecondaryDepth, Is.EqualTo(1));
                Assert.That(ent.Comp.Experience, Is.EqualTo(400f));
                Assert.That(ent.Comp.TrialReady, "a trial that was waiting when they were saved didn't reopen.");
                Assert.That(ent.Comp.Colour, Is.EqualTo(Color.FromHex("#FF8800FF")));
                Assert.That(ent.Comp.UndercurrentBarred);
                Assert.That(ent.Comp.Affinity?.Id, Is.EqualTo(Stasis));
                Assert.That(ent.Comp.Keystones, Is.Empty, "a Keystone that no longer exists was granted.");
                Assert.That(ent.Comp.Practice, Has.Count.EqualTo(1), "a power they don't have is still being trained.");
                Assert.That(ent.Comp.Practice["WGPsionicStillwater"], Is.EqualTo(2));
                Assert.That(ent.Comp.Astral);
                Assert.That(server.System<AlertsSystem>().IsShowingAlert(mob, "WGPsionicAstral"), "an Astral isn't shown it.");
                Assert.That(ent.Comp.Unsaved, Is.False, "a psion just read from their record is waiting to be written.");
            });

            var back = WGPsionicPersistenceSystem.Snapshot(7, ent.Comp);
            Assert.Multiple(() =>
            {
                Assert.That(back.ProfileId, Is.EqualTo(7));
                Assert.That(back.Rank, Is.EqualTo(3));
                Assert.That(back.PrimaryDiscipline, Is.EqualTo(Hush));
                Assert.That(back.SecondaryDiscipline, Is.EqualTo(Stasis));
                Assert.That(back.Experience, Is.EqualTo(400f));
                Assert.That(back.Affinity, Is.EqualTo(Stasis));
                Assert.That(Color.FromHex(back.Colour), Is.EqualTo(Color.FromHex("#FF8800FF")));
                Assert.That(back.UndercurrentBarred);
                Assert.That(back.Practice, Is.EqualTo("WGPsionicStillwater=2"));
                Assert.That(back.Astral);
            });

            // A record naming a discipline that is gone still makes a psion, without it.
            var other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var lost = persistence.Apply(other, new WolfgatePsion { ProfileId = 2, Rank = 1, PrimaryDiscipline = "WGNoSuchDiscipline", Colour = "" })!.Value;
            Assert.That(lost.Comp.Rank, Is.EqualTo(1));
            Assert.That(lost.Comp.Primary, Is.Null);

            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ASavedCharactersBodyIsWrittenAndForgotten()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var persistence = server.System<WGPsionicPersistenceSystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var profileId = await NewCharacter(db);

        EntityUid mob = default;
        Task? write = null;
        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ent = psionics.MakePsion(mob, 2, Hush)!.Value;
            Assert.That(ent.Comp.Unsaved, "a new psion isn't waiting to be written.");
            Assert.That(persistence.Save(mob), Is.Null, "a body that is nobody's saved character was written.");

            persistence.SetCharacter(mob, profileId);
            write = persistence.Save(mob);
            Assert.That(write, Is.Not.Null);
            Assert.That(ent.Comp.Unsaved, Is.False);
        });

        await write!;
        var read = await db.GetPsionAsync(profileId);
        Assert.That(read, Is.Not.Null, "a saved character's psion wasn't written.");
        Assert.That(read!.Rank, Is.EqualTo(2));
        Assert.That(read.PrimaryDiscipline, Is.EqualTo(Hush));

        await server.WaitPost(() => psionics.RemovePsion(mob));
        for (var i = 0; i < 40 && await db.GetPsionAsync(profileId) != null; i++)
        {
            await pair.RunTicksSync(5);
        }

        Assert.That(await db.GetPsionAsync(profileId), Is.Null, "taking psionics for good left the record behind.");

        await server.WaitPost(() => entMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }
}
