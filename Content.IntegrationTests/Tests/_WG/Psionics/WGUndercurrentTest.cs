using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Undercurrent;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Undercurrent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Undercurrent reaches only those who said yes, never during a fight, and one click ends it.</summary>
[TestFixture]
[TestOf(typeof(WGUndercurrentSystem))]
public sealed class WGUndercurrentTest
{
    private const string Reach = "WGPsionicReach";

    [Test]
    public async Task ReachNeedsConsentAndShakingItOffEndsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undercurrent = server.System<WGUndercurrentSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var psion = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(380f, -400f), map.MapId));
            var target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(382f, -400f), map.MapId));
            var ent = psionics.MakePsion(psion).Value;
            Assert.That(ent.Comp.Powers, Does.Contain((ProtoId<WGPsionicPowerPrototype>) Reach), "a latent has no Undercurrent page.");

            // Someone who has played this body and said nothing: the toggle starts off.
            var consent = entMan.EnsureComponent<ConsentComponent>(target);
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "the reach held someone who never said yes.");

            consent.ConsentSettings.Toggles[WGUndercurrentSystem.Gentle] = "on";
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.AskFirst] = "off";
            Assert.That(psionics.TryCast(ent, Reach, target, null), "the reach found nothing in someone who said yes.");
            Assert.That(undercurrent.IsReaching(psion, target));

            var tint = new WGUndercurrentPickMessage { Colour = Color.Red, Pattern = WGUndercurrentPattern.Breath, Clear = true, Seconds = 9999f };
            undercurrent.Use(psion, WGUndercurrentKind.Tint, tint);
            var under = entMan.GetComponent<WGUndercurrentComponent>(target);
            var now = server.Timing.CurTime;
            Assert.That(under.TintUntil, Is.GreaterThan(now), "the tint never arrived.");
            Assert.That(under.TintUntil - now, Is.LessThanOrEqualTo(System.TimeSpan.FromSeconds(WGUndercurrentLimits.MaxTint)), "a tint outlasted its cap.");
            Assert.That(under.Reaching, Has.Count.EqualTo(1), "the reached person isn't told who is reaching.");

            // Thoughts, urges and touch need the second toggle and Adult content.
            undercurrent.Use(psion, WGUndercurrentKind.Urge, new WGUndercurrentPickMessage { Option = "WGUrgeHum" });
            Assert.That(under.Urge, Is.Null, "an urge reached someone who only allowed the gentle half.");

            consent.ConsentSettings.Toggles[WGUndercurrentSystem.Suggestions] = "on";
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.Adult] = "on";
            undercurrent.Use(psion, WGUndercurrentKind.Urge, new WGUndercurrentPickMessage { Option = "WGUrgeHum" });
            Assert.That(under.Urge?.Id, Is.EqualTo("WGUrgeHum"), "an urge didn't reach someone who allowed it.");

            // An option of another kind is not an urge.
            under.Urge = null;
            undercurrent.Use(psion, WGUndercurrentKind.Urge, new WGUndercurrentPickMessage { Option = "WGTouchNose" });
            Assert.That(under.Urge, Is.Null);

            // Paced: the same power again at once does nothing.
            undercurrent.Use(psion, WGUndercurrentKind.Urge, new WGUndercurrentPickMessage { Option = "WGUrgeSmile" });
            Assert.That(under.Urge, Is.Null, "the Undercurrent isn't paced.");

            undercurrent.ShakeOff(target);
            Assert.That(undercurrent.IsReaching(psion, target), Is.False, "shaking it off left the reach.");
            Assert.That(under.TintUntil, Is.LessThanOrEqualTo(now), "shaking it off left the tint.");
            Assert.That(under.Reaching, Is.Empty);
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "a psion who was shaken off could reach again at once.");

            entMan.DeleteEntity(psion);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Shake It Off keeps a psion away for a while and takes back letting them in. Shut Them Out lasts the round.</summary>
    [Test]
    public async Task ShakingOffIsAPauseAndShuttingOutLasts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undercurrent = server.System<WGUndercurrentSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var psion = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(380f, -440f), map.MapId));
            var target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(382f, -440f), map.MapId));
            var ent = psionics.MakePsion(psion).Value;
            var toggles = entMan.EnsureComponent<ConsentComponent>(target).ConsentSettings.Toggles;
            toggles[WGUndercurrentSystem.Gentle] = "on";
            toggles[WGUndercurrentSystem.AskFirst] = "off";

            // Someone who let go but left a thread behind is shaken off as well.
            Assert.That(psionics.TryCast(ent, Reach, target, null));
            undercurrent.Use(psion, WGUndercurrentKind.Thread, new WGUndercurrentPickMessage { Seconds = 120f });
            undercurrent.Release(psion);
            var under = entMan.GetComponent<WGUndercurrentComponent>(target);
            var now = server.Timing.CurTime;
            Assert.That(under.ThreadUntil, Is.GreaterThan(now), "letting go cut the thread.");

            undercurrent.ShakeOff(target);
            var guard = entMan.GetComponent<WGUndercurrentGuardComponent>(target);
            Assert.That(under.ThreadUntil, Is.LessThanOrEqualTo(now), "shaking it off left the thread.");
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "they could reach again at once.");
            Assert.That(guard.ShutOut, Is.Empty, "shaking off blocked them for the round.");
            Assert.That(guard.ShakenUntil[psion], Is.EqualTo(now + WGUndercurrentSystem.ShakePause));

            // The pause over, they can reach again.
            guard.ShakenUntil[psion] = now;
            Assert.That(psionics.TryCast(ent, Reach, target, null), "the pause never wore off.");

            // Whoever asked to be asked first is asked again, however they answered before.
            guard.LetIn.Add(psion);
            undercurrent.ShakeOff(target);
            guard.ShakenUntil[psion] = now;
            toggles[WGUndercurrentSystem.AskFirst] = "on";
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "a psion who was shaken off was still let in.");
            toggles[WGUndercurrentSystem.AskFirst] = "off";
            Assert.That(psionics.TryCast(ent, Reach, target, null));

            undercurrent.ShakeOff(target, true);
            Assert.That(undercurrent.IsReaching(psion, target), Is.False, "shutting them out left the reach.");
            guard.ShakenUntil.Clear();
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "a psion who was shut out could reach again.");

            entMan.DeleteEntity(psion);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFightEndsItAndKeepsItOutForAWhile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undercurrent = server.System<WGUndercurrentSystem>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var psion = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(380f, -420f), map.MapId));
            var target = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(382f, -420f), map.MapId));
            var ent = psionics.MakePsion(psion).Value;
            var consent = entMan.EnsureComponent<ConsentComponent>(target);
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.Gentle] = "on";
            consent.ConsentSettings.Toggles[WGUndercurrentSystem.AskFirst] = "off";

            Assert.That(psionics.TryCast(ent, Reach, target, null));
            undercurrent.Use(psion, WGUndercurrentKind.Thread, new WGUndercurrentPickMessage { Seconds = 120f });
            var under = entMan.GetComponent<WGUndercurrentComponent>(target);
            Assert.That(under.ThreadUntil, Is.GreaterThan(server.Timing.CurTime));

            var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), FixedPoint2.New(5));
            server.System<DamageableSystem>().TryChangeDamage(target, blunt, true);
            Assert.That(undercurrent.IsReaching(psion, target), Is.False, "being hurt didn't end the reach.");
            Assert.That(under.ThreadUntil, Is.LessThanOrEqualTo(server.Timing.CurTime), "being hurt didn't cut the thread.");
            Assert.That(psionics.TryCast(ent, Reach, target, null), Is.False, "someone who was just hurt could be reached.");

            // Half a minute on, with nothing more happening to them, they can be reached again.
            var guard = entMan.GetComponent<WGUndercurrentGuardComponent>(target);
            guard.LastFight = server.Timing.CurTime - WGUndercurrentSystem.FightLock - System.TimeSpan.FromSeconds(1);
            Assert.That(psionics.TryCast(ent, Reach, target, null), "the fight never wore off.");

            entMan.DeleteEntity(psion);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public void APsionsOwnWordsAreMadeSafe()
    {
        Assert.That(WGUndercurrentSystem.Clean("  a [bold]walk[/bold]\n to   the deck "), Is.EqualTo("a boldwalk/bold to the deck"));
        Assert.That(WGUndercurrentSystem.Clean("see http://example.invalid/x www.example.invalid now"), Is.EqualTo("see now"));
        Assert.That(WGUndercurrentSystem.Clean("\"quoted\""), Is.EqualTo("quoted"), "a thought must never read as speech.");
        Assert.That(WGUndercurrentSystem.Clean(new string('a', 300)), Has.Length.EqualTo(WGUndercurrentLimits.MaxWords));
        Assert.That(WGUndercurrentSystem.Clean(" \n "), Is.Empty);
        Assert.That(WGUndercurrentSystem.Clean(null), Is.Empty);
    }
}
