#nullable enable
using System.Reflection;
using Content.IntegrationTests.Tests._WG.MentorObserve;
using Content.Server._WG.Srom;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Srom;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Srom;

/// <summary>Whose garden a player meets in the dream.</summary>
[TestFixture, TestOf(typeof(WGSromSystem))]
public sealed class WGSromReviewTest
{
    /// <summary>Paying for a loadout replaces the stored profile during the spawn. The garden must still be found.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SanctuaryIsFoundAfterPaidLoadout(bool paid)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await MentorObserveTest.BreathableMap(pair);
        var session = pair.Player!;
        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGSromCVars.Enabled, true);
            body = server.EntMan.Spawn("RMCMobSkrell", new MapCoordinates(0, 0, map));
            var store = server.ResolveDependency<IServerPreferencesManager>();
            var prefs = store.GetPreferences(session.UserId);
            var spawned = (HumanoidCharacterProfile) prefs.SelectedCharacter;
            if (paid)
                store.SetProfile(session.UserId, prefs.SelectedCharacterIndex, spawned.WithBankBalance(spawned.BankBalance - 50));
            var ev = new PlayerSpawnCompleteEvent(body, session, null, false, true, 0, EntityUid.Invalid, spawned);
            typeof(WGSromSystem).GetMethod("Identify", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(server.System<WGSromSystem>(), [ev]);
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.TryGetComponent<WGSromOwnerComponent>(body, out var owner), "No sanctuary was looked up.");
            Assert.That(owner!.ProfileId, Is.GreaterThan(0));
            server.CfgMan.SetCVar(WGSromCVars.Enabled, false);
        });
        await pair.CleanReturnAsync();
    }
}
