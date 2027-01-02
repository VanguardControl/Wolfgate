#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.AsfWatch;
using Content.Client._WG.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.AsfWatch;
using Content.Server.Power.Components;
using Content.Server.Roles.Jobs;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfWatch;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Shuttles.BUIStates;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>A watch desk with the test's player at it, and a way to press its keys by the words a player reads there.</summary>
public abstract class AsfWatchDeskTest : InteractionTest
{
    protected const string Radar = "WGAsfWatchConsole";
    protected const string Table = "WGAsfWatchChartTable";
    protected const string Corner = "WGAsfWatchDesk";
    protected const string Plotter = "WGPdvWatchDesk";

    /// <summary>The station the desk belongs to, when the player is one of its crew.</summary>
    protected EntityUid Home;
    private Enum _screen = RadarConsoleUiKey.Key;

    protected WGWatchWindow Desk => GetWindow<WGWatchWindow>();

    protected string Words(string key, params (string, object)[] args) =>
        Client.ResolveDependency<ILocalizationManager>().GetString("wg-watch-" + key, args);

    /// <summary>Opens a powered desk. With a job the test map becomes Lantern Post and the player one of its crew.</summary>
    protected async Task Open(string desk, string? job = null)
    {
        await SpawnTarget(desk);
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<ApcPowerReceiverComponent>(STarget!.Value).NeedsPower = false;
            if (job == null)
                return;
            var config = ProtoMan.Index<GameMapPrototype>("WGAsfLantern");
            Home = Server.System<StationSystem>()
                .InitializeNewStation(config.Stations.Values.First(), new[] { MapData.Grid.Owner }, config.MapName);
            Enlist(ServerSession, SPlayer, job, "Vale");
        });
        await Until(() => SEntMan.GetComponent<ApcPowerReceiverComponent>(STarget!.Value).Powered, "The desk has no power.");
        _screen = desk == Table ? WGAsfWatchChartUiKey.Key : RadarConsoleUiKey.Key;
        await SitDown();
    }

    /// <summary>Opens the screen of the desk that already stands there.</summary>
    protected async Task SitDown()
    {
        await Server.WaitPost(() => SEntMan.System<SharedUserInterfaceSystem>().OpenUi(STarget!.Value, _screen, SPlayer));
        await Until(() => TryFindWindow<WGWatchWindow>(out _), "The desk never opened.");
        await RunTicks(10);
    }

    /// <summary>The server takes the screen away, as it does when somebody walks off or the power fails.</summary>
    protected async Task WalkAway()
    {
        await Server.WaitPost(() => SEntMan.System<SharedUserInterfaceSystem>().CloseUi(STarget!.Value, _screen, SPlayer));
        await Until(() => !TryFindWindow<WGWatchWindow>(out _), "The desk stayed open.");
        await RunTicks(10);
    }

    /// <summary>Gives a player a place in Lantern Post's crew.</summary>
    protected void Enlist(ICommonSession session, EntityUid body, string job, string name)
    {
        var minds = SEntMan.System<SharedMindSystem>();
        var mind = minds.CreateMind(session.UserId, name);
        minds.TransferTo(mind, body);
        SEntMan.System<JobSystem>().MindAddJob(mind, job);
        var company = SEntMan.EnsureComponent<CompanyComponent>(body);
        company.CompanyName = "WGAsf";
        SEntMan.Dirty(body, company);
        SEntMan.System<WGWatchSystem>().Enrol(body, Home, session.UserId, name);
    }

    protected async Task Until(Func<bool> condition, string failure)
    {
        for (var tick = 0; tick < 300 && !condition(); tick++)
            await RunTicks(1);
        Assert.That(condition(), failure);
    }

    /// <summary>Everything of a kind that can be seen in a control, in the order it was put there.</summary>
    protected static IEnumerable<T> Seen<T>(Control parent) where T : Control
    {
        foreach (var child in parent.Children)
        {
            if (!child.Visible)
                continue;
            if (child is T match)
                yield return match;
            foreach (var inner in Seen<T>(child))
                yield return inner;
        }
    }

    /// <summary>The buttons with these words on them, on their tooltip or on a label inside.</summary>
    protected BaseButton[] Buttons(string words) => Seen<BaseButton>(Desk)
        .Where(b => b.ToolTip == words || b is Button { Text: { } text } && text == words
            || b is ContainerButton and not Button && Seen<Label>(b).Any(l => l.Text == words))
        .ToArray();

    protected bool Shows(string words) => Seen<Label>(Desk).Any(label => label.Text == words);

    /// <summary>Presses the button with these words. One that asks for a second press gets it.</summary>
    protected async Task Press(string words, int which = 0)
    {
        var found = Buttons(words);
        Assert.That(found.Length, Is.GreaterThan(which), $"There is no button \"{words}\".");
        var button = found[which];
        Assert.That(button.Disabled, Is.False, $"\"{words}\" can't be pressed.");
        if (button is WGWarnButton warn)
            await Arm(warn);
        await ClickControl(button);
        await RunTicks(5);
    }

    /// <summary>The first of the two presses, with neither a pause before the second nor a limit on it.</summary>
    protected async Task Arm(WGWarnButton button)
    {
        button.CooldownTime = TimeSpan.Zero;
        button.ResetTime = TimeSpan.FromMinutes(5);
        await ClickControl(button);
        Assert.That(button.IsArmed, "The first press only asks.");
    }

    protected async Task Type(string hint, string text)
    {
        var field = Seen<LineEdit>(Desk).LastOrDefault(f => f.PlaceHolder == Words(hint));
        Assert.That(field, Is.Not.Null, $"There is no field \"{Words(hint)}\".");
        await Client.WaitPost(() => field!.SetText(text, true));
    }

    /// <summary>A left click at a point of a control, counted from its top left corner.</summary>
    protected async Task ClickAt(Control control, Vector2 at)
    {
        var screen = new ScreenCoordinates(control.GlobalPixelPosition + at * control.UIScale, control.Window?.Id ?? default);
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, screen, default,
                at, at * control.UIScale));
            await RunTicks(1);
        }
    }

    /// <summary>One of the desk's own controls, whose types the client keeps to itself.</summary>
    protected Control Part(string type, int which = 0) =>
        Seen<Control>(Desk).Where(control => control.GetType().Name == type).ElementAt(which);
}
