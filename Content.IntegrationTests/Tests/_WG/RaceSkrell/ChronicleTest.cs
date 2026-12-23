#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Chronicle;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.RaceSkrell.Chronicle;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell's book comes back with its pages, takes one page a round and shows no more of a signer than others saw.</summary>
[TestFixture]
[TestOf(typeof(WGChronicleSystem))]
public sealed class ChronicleTest
{
    private const string SignAlert = "WGChronicleSign";

    [Test]
    public async Task TheDatabaseKeepsOnePageARoundAndTheNewestPages()
    {
        const int slot = 8;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        await db.SaveCharacterSlotAsync(user, prefs.GetPreferences(user).SelectedCharacter, slot);
        var profile = (await db.GetProfileIdsAsync(user.UserId))[slot];

        WolfgateChronicleEntry Page(int round) => new() { ProfileId = profile, RoundId = round, Time = DateTime.UtcNow, Text = $"page {round}" };

        Assert.That(await db.AddChronicleEntryAsync(Page(1), 3), Is.Not.Null);
        Assert.That(await db.AddChronicleEntryAsync(Page(1), 3), Is.Null, "two pages in one round");
        for (var round = 2; round <= 5; round++)
        {
            Assert.That(await db.AddChronicleEntryAsync(Page(round), 3), Is.Not.Null);
        }

        var pages = await db.GetChronicleAsync(profile);
        Assert.That(pages.Select(page => page.RoundId), Is.EqualTo(new[] { 5, 4, 3 }), "the oldest pages should fall out");

        Assert.That(await db.SetChronicleSignaturesAsync(pages[0].Id, "Ada\nBob"), Is.True);
        var listed = await db.GetPlayerChroniclesAsync(user.UserId);
        Assert.That(listed, Has.Count.EqualTo(3), "staff don't see every page");
        Assert.That(listed[0].Signatures, Is.EqualTo("Ada\nBob"));

        Assert.That((await db.DeleteChronicleEntryAsync(pages[0].Id))?.Text, Is.EqualTo("page 5"));
        Assert.That(await db.DeleteChronicleEntryAsync(pages[0].Id), Is.Null);
        Assert.That(await db.SetChronicleSignaturesAsync(pages[0].Id, "Cy"), Is.False, "a deleted page was signed");
        Assert.That(await db.GetChronicleAsync(profile), Has.Count.EqualTo(2));

        await db.SaveCharacterSlotAsync(user, null, slot);
        Assert.That(await db.GetChronicleAsync(profile), Is.Empty, "the pages outlived their character");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABookIsGivenWrittenSignedAndCleared()
    {
        const int slot = 0;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var chronicles = entMan.System<WGChronicleSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var session = pair.Player!;
        var user = session.UserId;
        var map = await SkrellTestKit.Deck(pair);

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        Task? saving = null;
        await server.WaitPost(() => saving = prefs.SetProfile(user, slot, HumanoidCharacterProfile.DefaultWithSpecies("Skrell")));
        await PoolManager.WaitUntil(server, () => saving!.IsCompleted, maxTicks: 300);
        var profile = (await db.GetProfileIdsAsync(user.UserId))[slot];
        await db.AddChronicleEntryAsync(new WolfgateChronicleEntry { ProfileId = profile, RoundId = -1, Time = DateTime.UtcNow, Text = "an old page" }, 50);

        EntityUid keeper = default;
        Entity<WGChronicleComponent> book = default;
        await server.WaitPost(() =>
        {
            keeper = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(user), keeper);
            var station = entMan.SpawnAttachedTo(null, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(keeper, new PlayerSpawnCompleteEvent(keeper, session, null, false, true, 1, station, Stored()), true);
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<WGChronicleKeeperComponent>(keeper).Book != null, maxTicks: 300);

        var other = await server.AddDummySession("signer");
        EntityUid signer = default;
        await server.WaitAssertion(() =>
        {
            var uid = entMan.GetComponent<WGChronicleKeeperComponent>(keeper).Book!.Value;
            book = (uid, entMan.GetComponent<WGChronicleComponent>(uid));
            Assert.That(chronicles.GetChronicle(uid)!.Pages.Select(page => page.Text), Is.EqualTo(new[] { "an old page" }), "the old page didn't come back");

            signer = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);
            entMan.System<MetaDataSystem>().SetEntityName(signer, "Harriet Vane");
            server.PlayerMan.SetAttachedEntity(other, signer);
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.IsHolding(keeper, uid) || hands.TryPickupAnyHand(keeper, uid, checkActionBlocker: false), Is.True);

            Assert.That(chronicles.TryAskSignature(keeper, book, signer), Is.False, "there is no page to sign yet");
            Assert.That(chronicles.TryWrite(signer, book, "not my book"), Is.False, "a stranger wrote in it");
            Assert.That(chronicles.TryWrite(keeper, book, "   "), Is.False);
            Assert.That(chronicles.TryWrite(keeper, book, new string('a', 401)), Is.False, "too long a page was taken");
            Assert.That(chronicles.TryWrite(keeper, book, "We lost the ship and kept the crew."), Is.True);
        });
        await PoolManager.WaitUntil(server, () => chronicles.GetChronicle(book.Owner) is { Written: true, Saving: false }, maxTicks: 300);

        await server.WaitAssertion(() =>
        {
            Assert.That(chronicles.TryWrite(keeper, book, "a second page"), Is.False, "two pages in one round");

            // What others see is what is signed.
            var inventory = entMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(signer, entMan.SpawnAttachedTo("ClothingBalaclavaSkiMaskBlack", map.GridCoords), "balaclava", silent: true, force: true));
            Assert.That(inventory.TryEquip(signer, entMan.SpawnAttachedTo("ClothingEyesGlassesSunglasses", map.GridCoords), "eyes", silent: true, force: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(chronicles.TryAskSignature(keeper, book, signer), Is.True);
            Assert.That(chronicles.GetChronicle(book.Owner)!.Pages[0].Signatures, Is.Empty, "it was signed without a yes");
            Assert.That(entMan.System<WGPlayerAskSystem>().TryAccept(signer, SignAlert), Is.True);
        });
        await PoolManager.WaitUntil(server, () => chronicles.GetChronicle(book.Owner)!.Pages[0].Signatures.Count == 1, maxTicks: 300);

        var stored = await db.GetChronicleAsync(profile);
        Assert.That(stored, Has.Count.EqualTo(2));
        Assert.That(stored[0].Signatures, Is.Not.Empty);
        Assert.That(stored[0].Signatures, Does.Not.Contain("Harriet"), "the book shows who was behind the mask");
        Assert.That(stored[0].Signatures, Does.Not.Contain(other.Name), "the book shows an account name");

        Task<bool>? removal = null;
        await server.WaitPost(() =>
        {
            Assert.That(chronicles.TryAskSignature(keeper, book, signer), Is.False, "the same player signed twice");
            removal = chronicles.RemovePage(stored[0].Id, "test");
        });
        await PoolManager.WaitUntil(server, () => removal!.IsCompleted, maxTicks: 300);
        await server.WaitAssertion(() =>
        {
            Assert.That(chronicles.GetChronicle(book.Owner)!.Pages, Has.Count.EqualTo(1), "staff removed it and the book still shows it");
            Assert.That(chronicles.TryWrite(keeper, book, "again"), Is.False, "a removed page can be written again in the same round");

            // A second arrival of the same character finds the book it has.
            Assert.That(chronicles.Give(keeper, user, profile, new List<WolfgateChronicleEntry>()), Is.Null, "there are two copies in one round");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ACharacterThatWasNeverSavedGetsNoBook()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var station = entMan.SpawnAttachedTo(null, map.GridCoords);
            var unsaved = HumanoidCharacterProfile.DefaultWithSpecies("Skrell").WithName("Never Saved");
            entMan.EventBus.RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, pair.Player!, null, false, true, 1, station, unsaved), true);
        });
        await pair.RunTicksSync(60);

        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<WGChronicleKeeperComponent>(mob).Book, Is.Null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public void TextIsCutCleanly()
    {
        Assert.That(WGChronicleRules.Clean("  a\0b\r\nc ", 10, true), Is.EqualTo("ab\nc"));
        Assert.That(WGChronicleRules.Clean("Ada\nBob", 10, false), Is.EqualTo("Ada Bob"));
        Assert.That(WGChronicleRules.Clean(new string('x', 500), WGChronicleRules.MaxText, true), Has.Length.EqualTo(400));
    }
}
