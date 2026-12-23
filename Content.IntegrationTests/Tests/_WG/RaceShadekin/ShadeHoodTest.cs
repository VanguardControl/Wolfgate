#nullable enable
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceShadekin;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.RaceShadekin.ShadeHood;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Overlays;
using Content.Shared.VendingMachines;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>A shade hood takes two seconds to pull up, weakens the light by a step and costs a Shadekin its night vision.</summary>
[TestFixture]
[TestOf(typeof(WGShadeHoodSystem))]
public sealed class ShadeHoodTest : WolfmedGameTest
{
    private const string Cloak = "WGClothingNeckShadeHood";
    private static readonly ProtoId<VendingMachineInventoryPrototype> ClothesMate = "ClothesMateInventory";

    private EntityUid _body;
    private EntityUid _cloak;

    private bool HoodUp => SEntMan.System<WGShadekinShadeSystem>().EyesCovered(_body);

    private void Toggle() => SEntMan.EventBus.RaiseLocalEvent(_cloak, new ToggleClothingEvent { Performer = _body });

    private async Task Dress()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            _body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            _cloak = SEntMan.SpawnAttachedTo(Cloak, map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, _cloak, "neck", force: true), Is.True);
        });
        await RunSeconds(2);
    }

    [Test]
    public async Task GoesUpSlowlyAndCoversTheEyes()
    {
        await Dress();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.True, "a cloak with the hood down covers the eyes");
            Toggle();
            Assert.That(HoodUp, Is.False, "the hood went up at once");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(HoodUp, Is.False, "the hood went up too soon"));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True, "the hood never went up");
            Assert.That(SEntMan.GetComponent<ShadekinComponent>(_body).CurrentState, Is.EqualTo(ShadekinState.Dark));
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.False, "it sees through the hood");
            Toggle();
            Assert.That(HoodUp, Is.False, "pushing it back takes time");
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<NightVisionComponent>(_body).Enabled, Is.True));
    }

    [Test]
    public async Task TakesOneStepOffTheLight()
    {
        await Dress();
        await Server.WaitAssertion(Toggle);
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HoodUp, Is.True);
            var shade = SEntMan.System<WGShadekinShadeSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(shade.Felt(_body, ShadekinState.Extreme), Is.EqualTo(ShadekinState.High));
                Assert.That(shade.Felt(_body, ShadekinState.High), Is.EqualTo(ShadekinState.Annoying));
                Assert.That(shade.Felt(_body, ShadekinState.Annoying), Is.EqualTo(ShadekinState.Low));
                Assert.That(shade.Felt(_body, ShadekinState.Low), Is.EqualTo(ShadekinState.Low), "a lit room heals under the hood");
                Assert.That(shade.Felt(_body, ShadekinState.Dark), Is.EqualTo(ShadekinState.Dark));
            });
        });
    }

    [Test]
    public async Task TheClothesMateSellsIt()
    {
        await Server.WaitAssertion(() => Assert.That(SProtoMan.Index(ClothesMate).StartingInventory.ContainsKey(Cloak), Is.True));
    }
}
