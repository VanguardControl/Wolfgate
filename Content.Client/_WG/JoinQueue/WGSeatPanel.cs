using Content.Shared._WG.JoinQueue;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.JoinQueue;

/// <summary>
/// Tells a player in the lobby or a ghost where they stand with a seat in the round, with buttons to take one or to let
/// others go first. Hidden while there is nothing to wait for.
/// </summary>
public sealed class WGSeatPanel : PanelContainer
{
    private const float TextWidth = 330;
    private const float ButtonWidth = 150;

    private static readonly Color Waiting = Color.FromHex("#4F9CF7");
    private static readonly Color Free = Color.FromHex("#4FC37B");
    private static readonly Color Attention = Color.FromHex("#F0A830");

    private readonly StyleBoxFlat _box = new()
    {
        BackgroundColor = Color.FromHex("#12161FE6"),
        BorderThickness = new Thickness(4, 0, 0, 0),
        ContentMarginLeftOverride = 16,
        ContentMarginRightOverride = 12,
        ContentMarginTopOverride = 8,
        ContentMarginBottomOverride = 8,
    };

    private WGSeatClientSystem? _seats;
    private WGSeatRequest _asks;

    /// <summary>The heading, which says how things stand.</summary>
    public readonly Label Title = new() { StyleClasses = { "LabelKeyText" } };

    public readonly RichTextLabel Text = new();

    /// <summary>Takes the seat on offer, or gets the player in line.</summary>
    public readonly Button Accept = new();

    /// <summary>Lets others go first.</summary>
    public readonly Button Decline = new();

    public WGSeatPanel()
    {
        Visible = false;
        MouseFilter = MouseFilterMode.Stop;
        PanelOverride = _box;

        Accept.AddStyleClass("ButtonAccept");
        Accept.OnPressed += _ => _seats?.Ask(_asks);
        Decline.Text = Loc.GetString("wg-seat-button-pause");
        Decline.OnPressed += _ => _seats?.Ask(WGSeatRequest.Pause);

        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 12,
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SetWidth = TextWidth,
                    VerticalAlignment = VAlignment.Center,
                    Children = { Title, Text },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SeparationOverride = 4,
                    MinWidth = ButtonWidth,
                    VerticalAlignment = VAlignment.Center,
                    Children = { Accept, Decline },
                },
            },
        });
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _seats = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<WGSeatClientSystem>();
        _seats.Changed += Show;
        Show();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        if (_seats != null)
            _seats.Changed -= Show;
        _seats = null;
    }

    private void Show()
    {
        if (_seats == null)
            return;

        Visible = _seats.Matters;
        if (!Visible)
            return;

        var state = _seats.State;
        var time = JoinQueueText.Clock(_seats.SecondsLeft ?? 0);
        switch (state.Status)
        {
            case WGSeatStatus.Offered:
                Say("wg-seat-panel-offered", Loc.GetString("wg-seat-panel-offered-text", ("time", time)), Free);
                Offer("wg-seat-button-take", WGSeatRequest.Take, others: true);
                break;
            case WGSeatStatus.Seated:
                Say("wg-seat-panel-seated",
                    Loc.GetString(_seats.Watching ? "wg-seat-panel-seated-ghost" : "wg-seat-panel-seated-lobby", ("time", time)),
                    Attention);
                Offer(null, default, others: true);
                break;
            case WGSeatStatus.Waiting:
                Say("wg-seat-panel-waiting",
                    Loc.GetString("wg-seat-panel-waiting-text",
                        ("position", state.Position),
                        ("waiting", state.Waiting),
                        ("estimate", Estimate(state.EstimateSeconds))),
                    Waiting);
                Offer(null, default, others: true);
                break;
            case WGSeatStatus.Paused:
                var why = state.Why switch
                {
                    WGSeatNews.Missed => "wg-seat-panel-missed",
                    WGSeatNews.Ended => "wg-seat-panel-ended",
                    _ => "wg-seat-panel-paused",
                };
                Say(why, Loc.GetString($"{why}-text", ("position", state.Position)), state.Why == WGSeatNews.Nothing ? Waiting : Attention);
                Offer("wg-seat-button-ready", WGSeatRequest.Wait);
                break;
            case WGSeatStatus.Out:
                Say("wg-seat-panel-out", Loc.GetString("wg-seat-panel-out-text"), Waiting);
                Offer("wg-seat-button-wait", WGSeatRequest.Wait);
                break;
        }
    }

    private void Say(string title, string text, Color color)
    {
        _box.BorderColor = color;
        Title.FontColorOverride = color;
        Title.Text = Loc.GetString(title);
        Text.SetMessage(FormattedMessage.FromUnformatted(text));
    }

    /// <summary>Sets the buttons: one to accept something, if there is anything, and the one that lets others go first.</summary>
    private void Offer(string? accept, WGSeatRequest asks, bool others = false)
    {
        _asks = asks;
        Accept.Visible = accept != null;
        if (accept != null)
            Accept.Text = Loc.GetString(accept);
        Decline.Visible = others;
    }

    private static string Estimate(int seconds)
    {
        if (seconds == MsgJoinQueueUpdate.NoEstimate)
            return Loc.GetString("wg-seat-estimate-unknown");

        var minutes = JoinQueueText.MinutesLeft(seconds);
        return minutes == 0
            ? Loc.GetString("wg-seat-estimate-soon")
            : Loc.GetString("wg-seat-estimate-minutes", ("minutes", minutes));
    }
}
