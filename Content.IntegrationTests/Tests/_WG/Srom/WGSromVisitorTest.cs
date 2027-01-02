#nullable enable
using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.IntegrationTests.Tests._WG.MentorObserve;
using Content.Server._WG.Srom;
using Content.Shared._WG.Srom;
using Content.Shared.Humanoid;
using Content.Shared.Verbs;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Srom;

/// <summary>Exercise real minds, verbs, saved records and the placement action under server control.</summary>
[TestFixture, TestOf(typeof(WGSromSystem))]
public sealed class WGSromVisitorTest
{
    [TestCase("WGMobMoyo", true)]
    [TestCase("RMCMobSkrell", false)]
    public async Task AGuestLeavesOneMemory(string species, bool pearl)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var system = server.System<WGSromSystem>();
        var rate = (int) server.Timing.TickRate;
        var water = await MentorObserveTest.BreathableMap(pair);
        var (host, body) = await MentorObserveTest.Embodied(pair, "Host", water, "RMCMobSkrell");
        var (guest, visitor) = await MentorObserveTest.Embodied(pair, "Guest", water, species);
        var dir = server.ResolveDependency<IResourceManager>().UserData;
        var file = new ResPath($"/srom/{host.UserId.UserId:N}-81.json");
        var skin = Color.FromHex("#24A9BC");
        var eyes = Color.FromHex("#C44B85");
        EntityUid gift = default;
        EntityUid Owner() => host.AttachedEntity!.Value;
        EntityUid Friend() => guest.AttachedEntity!.Value;
        Verb? Choice(EntityUid user, EntityUid target, string key) =>
            server.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(Verb))
                .SingleOrDefault(v => v.Text == Loc.GetString(key));
        EntityUid FindGift()
        {
            var grid = em.GetComponent<TransformComponent>(Owner()).GridUid;
            var query = em.EntityQueryEnumerator<WGSromKeepsakeComponent, TransformComponent>();
            while (query.MoveNext(out var entity, out _, out var transform))
            {
                if (transform.GridUid == grid && !em.IsQueuedForDeletion(entity))
                    return entity;
            }
            Assert.Fail("Expected an offering in this dream.");
            return default;
        }
        bool Paint(EntityUid who, WGSromBrush kind, float x = 1.5f)
        {
            var grid = em.GetComponent<TransformComponent>(Owner()).GridUid!.Value;
            var action = new WGSromShapeEvent { Target = new EntityCoordinates(grid, x, .5f), Brush = kind };
            em.EventBus.RaiseLocalEvent(who, action);
            return action.Handled;
        }
        void Wake() => em.EventBus.RaiseLocalEvent(Owner(), new WGSromWakeEvent());
        void Invite() => Assert.That(system.Invite(body, visitor) && system.Accept(body, visitor));
        void CheckColours()
        {
            var visuals = server.System<SharedAppearanceSystem>();
            Assert.That(visuals.TryGetData<Color>(gift, WGSromVisual.Petals, out var p) && p == skin);
            Assert.That(visuals.TryGetData<Color>(gift, WGSromVisual.Heart, out var h) && h == eyes);
        }

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGSromCVars.Enabled, true);
            var owner = em.EnsureComponent<WGSromOwnerComponent>(body);
            owner.User = host.UserId;
            owner.ProfileId = 81;
            var colors = em.GetComponent<HumanoidAppearanceComponent>(visitor);
            colors.SkinColor = skin;
            colors.EyeColor = eyes;
            dir.CreateDir(new ResPath("/srom"));
            var garden = Enumerable.Range(0, 47).Select(i => new { X = i % 24 - 12, Y = i / 24 - 8, Kind = 0 });
            dir.WriteAllText(file, JsonSerializer.Serialize(new { Version = 1, Palette = 1, Form = 0, Garden = garden }));
            Invite();
        });
        await pair.RunTicksSync(5 * rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(Choice(Owner(), Owner(), "wg-srom-offer-memory"), Is.Null);
            Choice(Friend(), Friend(), "wg-srom-offer-memory")!.Act!();
            gift = FindGift();
            Assert.That(Choice(Friend(), gift, "wg-srom-keep"), Is.Null);
            Assert.That(Paint(Owner(), WGSromBrush.Place), Is.False);
            Assert.That(Paint(Owner(), WGSromBrush.Pearl), Is.False);
            Choice(Owner(), gift, "wg-srom-release")!.Act!();
            Assert.That(Choice(Friend(), Friend(), "wg-srom-offer-memory"), Is.Null);
            Assert.That(Paint(Owner(), WGSromBrush.Lantern, 2.5f));
            Wake();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(gift), Is.False);
            Invite();
        });
        await pair.RunTicksSync(5 * rate);
        await server.WaitAssertion(() =>
        {
            Choice(Friend(), Friend(), "wg-srom-offer-memory")!.Act!();
            gift = FindGift();
            var keep = Choice(Owner(), gift, "wg-srom-keep")!;
            keep.Act!();
            Assert.That(Paint(Owner(), WGSromBrush.Place), Is.False, "A full garden must stay intact.");
            Assert.That(Paint(Owner(), WGSromBrush.Erase, 2.5f));
            Assert.That(Paint(Owner(), WGSromBrush.Place), Is.False, "Making space cannot accept an offer.");
            keep.Act!();
            Assert.That(Paint(Friend(), WGSromBrush.Place), Is.False);
            Assert.That(Paint(Owner(), WGSromBrush.Place));
            Assert.That(Paint(Owner(), WGSromBrush.Place, 3.5f), Is.False);
            Assert.That(Paint(Owner(), WGSromBrush.Willow), Is.False);
            if (!pearl)
                em.GetComponent<HumanoidAppearanceComponent>(visitor).SkinColor = Color.Black;
            using var stream = dir.OpenRead(file);
            Assert.That(stream.Length, Is.LessThanOrEqualTo(8192));
            using var saved = JsonDocument.Parse(stream);
            Assert.That(saved.RootElement.GetProperty("Garden").GetArrayLength(), Is.EqualTo(48));
            Wake();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() => Assert.That(system.Begin(body)));
        await pair.RunTicksSync(5 * rate);
        await server.WaitAssertion(() =>
        {
            gift = FindGift();
            if (pearl)
            {
                Assert.That(server.System<SharedAppearanceSystem>().TryGetData<bool>(gift, WGSromVisual.Still,
                    out var still) && still);
            }
            else
                CheckColours();
            Assert.That(Paint(Owner(), WGSromBrush.Erase));
            Wake();
        });
        await pair.RunTicksSync(rate);
        await server.WaitAssertion(() =>
        {
            using var stream = dir.OpenRead(file);
            using var saved = JsonDocument.Parse(stream);
            Assert.That(saved.RootElement.GetProperty("Garden").GetArrayLength(), Is.EqualTo(47));
            dir.Delete(file);
            server.CfgMan.SetCVar(WGSromCVars.Enabled, false);
        });
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
