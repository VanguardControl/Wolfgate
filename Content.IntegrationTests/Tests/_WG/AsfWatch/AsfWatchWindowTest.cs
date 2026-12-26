#nullable enable
using Content.Client._WG.AsfWatch;
using Content.Shared.Paper;
using Content.Client.Shuttles.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Shared._WG.AsfWatch;
using Content.Shared._WG.CCVar;
using Content.Shared.Shuttles.BUIStates;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Exercise the actual client windows and their lifetime, including reopening the same desk.</summary>
[TestFixture]
public sealed class AsfWatchWindowTest : InteractionTest
{
    [Test]
    public async Task ChartClosesAndReopens()
    {
        await SpawnTarget("WGAsfWatchChartTable");
        var desk = STarget!.Value;
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        const WGAsfWatchChartUiKey key = WGAsfWatchChartUiKey.Key;
        await Server.WaitPost(() => SEntMan.GetComponent<ApcPowerReceiverComponent>(desk).NeedsPower = false);
        for (var i = 0; i < 2; i++)
        {
            await Server.WaitPost(() => ui.OpenUi(desk, key, SPlayer));
            await RunTicks(10);
            var table = GetWindow<WGWatchWindow>();
            Assert.That(table.IsChart);
            Assert.That(table.Scanner, Is.Null);
            Assert.That(TryFindWindow<RadarConsoleWindow>(out _), Is.False);
            await Server.WaitPost(() => ui.CloseUi(desk, key, SPlayer));
            await RunTicks(5);
            Assert.That(TryFindWindow<WGWatchWindow>(out _), Is.False);
        }
    }

    [Test]
    public async Task ConsoleRetainsRadar()
    {
        await SpawnTarget("WGAsfWatchConsole");
        var desk = STarget!.Value;
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<ApcPowerReceiverComponent>(desk).NeedsPower = false;
            ui.OpenUi(desk, RadarConsoleUiKey.Key, SPlayer);
        });
        await RunTicks(10);
        var watch = GetWindow<WGWatchWindow>();
        Assert.That(watch.Scanner, Is.Not.Null);
        Assert.That(watch.IsChart, Is.False);
        await Client.WaitAssertion(() =>
        {
            watch.Select(true);
            Assert.That(watch.IsChart);
            watch.Select(false);
            Assert.That(watch.IsChart, Is.False);
            watch.OpenLog();
            Assert.That(watch.ShowingBook, Is.False);
        });
        await Server.WaitPost(() => ui.CloseUi(desk, RadarConsoleUiKey.Key, SPlayer));
        await RunTicks(5);
        Assert.That(TryFindWindow<WGWatchWindow>(out _), Is.False);
    }

    /// <summary>The desk draws its own dial, so what it hides must never be saved for mass scanners, helms and gunnery.</summary>
    [Test]
    public async Task DeskLeavesOtherRadarsAlone()
    {
        await SpawnTarget("WGAsfWatchConsole");
        var desk = STarget!.Value;
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var original = (cfg.GetCVar(WolfgateCVars.RadarShowIff), cfg.GetCVar(WolfgateCVars.RadarShowIffDetailed),
            cfg.GetCVar(WolfgateCVars.RadarAzimuth));
        try
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(WolfgateCVars.RadarShowIff, true);
                cfg.SetCVar(WolfgateCVars.RadarShowIffDetailed, true);
                cfg.SetCVar(WolfgateCVars.RadarAzimuth, 0);
            });
            await Server.WaitPost(() =>
            {
                SEntMan.GetComponent<ApcPowerReceiverComponent>(desk).NeedsPower = false;
                ui.OpenUi(desk, RadarConsoleUiKey.Key, SPlayer);
            });
            await RunTicks(10);
            await Client.WaitPost(() => GetWindow<WGWatchWindow>().Scanner!.ShowIFF = false);
            await RunTicks(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(cfg.GetCVar(WolfgateCVars.RadarAzimuth), Is.Zero, "Other radars must keep their bearing marks.");
                Assert.That(cfg.GetCVar(WolfgateCVars.RadarShowIff), "The desk's IFF key must stay on the desk.");
                Assert.That(cfg.GetCVar(WolfgateCVars.RadarShowIffDetailed));
            });
            await Server.WaitPost(() => ui.CloseUi(desk, RadarConsoleUiKey.Key, SPlayer));
            await RunTicks(5);
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(WolfgateCVars.RadarShowIff, original.Item1);
                cfg.SetCVar(WolfgateCVars.RadarShowIffDetailed, original.Item2);
                cfg.SetCVar(WolfgateCVars.RadarAzimuth, original.Item3);
            });
        }
    }

    [Test]
    public async Task LooseVolumeOpensWithPaperData()
    {
        await SpawnTarget("WGAsfWatchLogbook");
        var book = STarget!.Value;
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() => ui.OpenUi(book, PaperComponent.PaperUiKey.Key, SPlayer));
        await RunTicks(10);
        Assert.That(GetWindow<WGWatchPaperWindow>().IsOpen);
        Assert.That(TryFindWindow<WGWatchWindow>(out _), Is.False);
        await Server.WaitPost(() => ui.CloseUi(book, PaperComponent.PaperUiKey.Key, SPlayer));
        await RunTicks(5);
        Assert.That(TryFindWindow<WGWatchPaperWindow>(out _), Is.False);
    }
}
