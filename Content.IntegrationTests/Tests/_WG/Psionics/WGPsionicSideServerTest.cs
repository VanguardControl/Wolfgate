#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Academy;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// On a side server, which shares the main one's database, an Esper is all they were when the main server last saved them.
/// They leave as they came: nothing grows, nobody signs, no way in works, and what a storyteller changes goes with the round.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicPersistenceSystem))]
public sealed class WGPsionicSideServerTest
{
    private const string Stasis = "WGPsionicStasis";
    private const string Catch = "WGPsionicCatch";
    private const string Slot = "psionic_lobe";
    private const string Practice = $"{Catch}=2";
    private const string Seen = "Reading=2026-12-25,Stillness=2026-12-25";

    /// <summary>Gives a server a role as if it had started with it. Whoever does puts it back to <see cref="WGSideRole.Off"/>.</summary>
    public static void SetRole(RobustIntegrationTest.ServerIntegrationInstance server, WGSideRole role)
    {
        typeof(WGSideServerManager).GetProperty(nameof(WGSideServerManager.Role))!.SetValue(server.ResolveDependency<WGSideServerManager>(), role);
    }

    [Test]
    public async Task AnEsperComesAboardWholeAndLeavesAsTheyCame()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var register = server.System<WGEsperRegisterSystem>();
        var bonds = server.System<WGCoherencySystem>();
        var psionics = server.System<WGPsionicsSystem>();
        var persistence = server.System<WGPsionicPersistenceSystem>();
        var map = await pair.CreateTestMap();
        for (var i = 0; i < 100 && !register.Ready; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(register.Ready, "The register was never read.");

        // What the main server saves while this one runs, so none of it was there when this one started.
        var user = pair.Player!.UserId;
        var id = (await db.GetProfileIdsAsync(user.UserId))[0];
        var friend = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(friend, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        var friendId = (await db.GetProfileIdsAsync(friend.UserId))[0];
        var (first, second) = WGCoherency.Pair(id, friendId);
        await db.SavePsionAsync(new WolfgatePsion
        {
            ProfileId = id, Rank = 2, PrimaryDiscipline = Stasis, Experience = 10f, Colour = "#6FB6FFFF", Practice = Practice,
        });
        await db.SavePsionBondAsync(new WolfgatePsionBond { FirstId = first, SecondId = second, Strength = 40f });
        await db.SaveEsperFileAsync(new WolfgateEsperFile
        {
            ProfileId = id, Number = 90001, Name = "Ada Lark", Species = "Human", Seen = Seen, Certificate = (int) WGEsperCertificate.Spark, Signer = "Bo Reed",
        });

        EntityUid mob = default;
        EntityUid other = default;
        SetRole(server, WGSideRole.Side);
        try
        {
            await server.WaitPost(() =>
            {
                var station = entMan.Spawn(null, MapCoordinates.Nullspace);
                var profile = (HumanoidCharacterProfile) server.ResolveDependency<IServerPreferencesManager>().GetPreferences(user).Characters[0];
                mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
                persistence.SetCharacter(other, friendId);
                entMan.EventBus.RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, pair.Player!, null, false, true, 1, station, profile), true);
            });
            for (var i = 0; i < 300 && !HasCard(); i++)
            {
                await pair.RunTicksSync(1);
            }

            Assert.That(HasCard(), "A certificate signed on the main server isn't in their pocket.");
            Task? writes = null;
            await server.WaitAssertion(() =>
            {
                var psion = entMan.GetComponent<WGPsionComponent>(mob);
                var ent = new Entity<WGPsionComponent>(mob, psion);
                Assert.That((psion.Rank, psion.Primary?.Id, psion.Experience), Is.EqualTo((2, Stasis, 10f)), "They aren't who they were.");
                Assert.That(bonds.Strength(mob, other), Is.EqualTo(40f), "Their Coherency wasn't read.");

                // Growth stands still, and a power that isn't trained asks nothing for training it.
                var progression = server.System<WGPsionicProgressionSystem>();
                progression.Stillness(ent, 600f);
                progression.Careful(ent, 10);
                progression.Company(ent, 10f);
                Assert.That(psion.Experience, Is.EqualTo(10f), "They earned something that is lost.");
                Assert.That(bonds.Care(other, mob), Is.False, "A bond grew that is lost.");
                psionics.SetHolds(ent, 2);
                Assert.That(psionics.TryCast(ent, Catch, null, null), "Catch was refused.");
                Assert.That((psion.Strain, psion.Practice.GetValueOrDefault(Catch)), Is.EqualTo((0, 2)), "Training that is lost burnt them.");

                // The desk reads files and changes none.
                var file = register.Find(id)!;
                Assert.That(register.Saw(mob, WGEsperProof.BlindPlate), Is.EqualTo(WGEsperSeenResult.Nothing));
                Assert.That(new[] { register.NoSign(file, other, mob), register.NoAsk(file, other), register.NoAnswer(file, other, true), register.NoStrike(file, other) },
                    Is.All.EqualTo(server.ResolveDependency<ILocalizationManager>().GetString("wg-side-only-main")));

                // Nobody goes deeper, whatever they have: no shrine calls or takes them, and no pin does.
                progression.Grant(ent, 100000f);
                Assert.That(psion.Experience, Is.EqualTo(progression.Needed(psion)));
                Assert.That(psion.TrialReady, Is.False, "They were sent to look for a trial that is lost.");
                Assert.That(server.System<WGPsionicUndertowSystem>().ToggleLook(mob));
                var shrine = entMan.SpawnAttachedTo(WGPsionicShrineSystem.RelicShrine, map.GridCoords);
                Assert.That(server.System<WGPsionicShrineSystem>().Approach((shrine, entMan.GetComponent<WGPsionicShrineComponent>(shrine)), mob), Is.False,
                    "A shrine held a trial that is lost.");
                psionics.MakePsion(mob, WGPsionicRanks.Max);
                var pin = entMan.SpawnAttachedTo("WGEsperAstralPin", map.GridCoords);
                Assert.That(server.System<InventorySystem>().TryEquip(mob, pin, "neck"));
                Assert.That(psion.Astral, Is.False, "A pin took that is lost.");

                // Nobody becomes one, and the lobe is still good.
                var body = server.System<SharedBodySystem>();
                var lobe = entMan.SpawnAttachedTo("WGOrganPsionicLobe", map.GridCoords);
                var head = body.GetBodyChildrenOfType(other, BodyPartType.Head).First().Id;
                Assert.That(body.TryCreateOrganSlot(head, Slot, out _) && body.InsertOrgan(head, lobe, Slot));
                Assert.That(psionics.IsPsion(other), Is.False, "The lobe woke somebody who won't stay awake.");
                Assert.That(entMan.GetComponent<WGPsionicLobeComponent>(lobe).Spent, Is.False);

                // All that a storyteller did above, written the way it always is, and then the end of it.
                bonds.Set(mob, other, 90f);
                writes = Task.WhenAll(persistence.Save(mob)!, bonds.SaveAll(), register.SaveAll());
                psionics.RemovePsion(mob);
            });
            await writes!;
            await pair.RunTicksSync(10);

            var kept = await db.GetPsionAsync(id);
            Assert.That((kept?.Rank, kept?.Experience, kept?.Practice), Is.EqualTo(((int?) 2, (float?) 10f, Practice)), "Their record was changed.");
            Assert.That((await db.GetPsionBondsAsync(id)).Single().Strength, Is.EqualTo(40f), "Their Coherency was changed.");
            Assert.That((await db.GetEsperFilesAsync()).Single(f => f.ProfileId == id).Seen, Is.EqualTo(Seen), "Their file was changed.");
        }
        finally
        {
            SetRole(server, WGSideRole.Off);
            await db.DeletePsionAsync(id);
            await db.SaveCharacterSlotAsync(friend, null, 0);
            await server.WaitPost(() => register.Forget(id));
        }

        await pair.CleanReturnAsync();
        return;

        bool HasCard() => entMan.EntityQuery<WGEsperCertificateComponent>().Any(c => c.ProfileId == id);
    }
}
