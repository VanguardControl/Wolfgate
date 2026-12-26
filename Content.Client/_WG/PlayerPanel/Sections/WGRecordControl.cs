using System.Globalization;
using Content.Client._WG.FontAwesome;
using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The Record tab: handover note, notes, bans, whitelists, playtime, timeline and latest logs.</summary>
public sealed class WGRecordControl : WGPlayerPanelSectionControl
{
    private readonly LineEdit _handover = new() { HorizontalExpand = true };
    private readonly RichTextLabel _handoverBy = Note(string.Empty);
    private readonly BoxContainer _notes = Stack();
    private readonly BoxContainer _bans = Stack();
    private readonly BoxContainer _roleBans = Stack();
    private readonly BoxContainer _whitelists = Stack();
    private readonly BoxContainer _playtime = Stack();
    private readonly BoxContainer _timeline = Stack();
    private readonly BoxContainer _logs = Stack();

    /// <summary>The note the server last sent. The field only follows it while nothing else was typed.</summary>
    private string _savedHandover = string.Empty;

    /// <summary>What the viewer saved and the server hasn't sent back yet, as it was typed.</summary>
    private string? _submittedHandover;

    public override string Id => WGPlayerPanelIds.Record;

    protected override void Build()
    {
        _handover.PlaceHolder = Loc.GetString("wg-player-panel-handover-placeholder");
        _handover.OnTextEntered += _ => SaveHandover();
        AddChild(Heading(Loc.GetString("wg-player-panel-heading-handover")));
        AddChild(Note(Loc.GetString("wg-player-panel-handover-note")));
        var handover = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 4, HorizontalExpand = true };
        handover.AddChild(_handover);
        handover.AddChild(ActionButton("SetHandover", args: SubmitHandover));
        AddChild(handover);
        AddChild(_handoverBy);

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-notes")));
        AddChild(_notes);
        AddChild(Row(ActionButton("OpenNotes", "clipboard")));

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-bans")));
        AddChild(_bans);
        AddChild(Heading(Loc.GetString("wg-player-panel-heading-role-bans")));
        AddChild(_roleBans);
        AddChild(Row(ActionButton("OpenBans", "folder-open"), ActionButton("Ban", "gavel"), ActionButton("Kick", "arrow-right-from-bracket")));

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-whitelists")));
        AddChild(_whitelists);
        AddChild(Row(ActionButton("AddWhitelist"), ActionButton("RemoveWhitelist"), ActionButton("OpenWhitelists", "user-shield")));

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-playtime")));
        AddChild(_playtime);

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-timeline")));
        AddChild(_timeline);

        AddChild(Heading(Loc.GetString("wg-player-panel-heading-logs")));
        AddChild(_logs);
        AddChild(Row(ActionButton("LoadLogs", "rotate"), ActionButton("OpenLogs", "magnifying-glass")));
    }

    protected override void SubjectChanged()
    {
        _handover.Text = string.Empty;
        _savedHandover = string.Empty;
        _submittedHandover = null;
        _logs.RemoveAllChildren();
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is WGPlayerPanelLogsData logs)
        {
            ShowLogs(logs.Logs);
            return;
        }

        if (data is not WGPlayerPanelRecordData record)
            return;

        // The viewer's own note comes back trimmed. The field takes that over too, unless they typed on after saving.
        var saved = _submittedHandover != null && WGPlayerPanelIds.TrimHandover(_submittedHandover) == record.Handover;
        if (_handover.Text == _savedHandover || saved && _handover.Text == _submittedHandover)
            _handover.Text = record.Handover;

        if (saved)
            _submittedHandover = null;

        _savedHandover = record.Handover;
        _handoverBy.Visible = record.Handover.Length > 0;
        _handoverBy.SetMessage(Loc.GetString("wg-player-panel-handover-by", ("by", record.HandoverBy)));

        Fill(_notes, record.Notes, record.NotesTotal);
        Fill(_bans, record.Bans, record.BansTotal);
        Fill(_roleBans, record.RoleBans, record.RoleBansTotal);

        _whitelists.RemoveAllChildren();
        if (record.Whitelisted is { } whitelisted)
        {
            _whitelists.AddChild(Line(Loc.GetString("wg-player-panel-line-whitelist"),
                Loc.GetString(whitelisted ? "wg-player-panel-yes" : "wg-player-panel-no")));
            _whitelists.AddChild(Line(Loc.GetString("wg-player-panel-line-role-whitelists"),
                record.JobWhitelists?.ToString() ?? Loc.GetString("wg-player-panel-hidden")));
        }
        else
        {
            _whitelists.AddChild(Note(Loc.GetString("wg-player-panel-hidden")));
        }

        _playtime.RemoveAllChildren();
        foreach (var time in record.Playtime)
        {
            _playtime.AddChild(Line(time.Name, Loc.GetString("wg-player-panel-hours", ("hours", (int) time.Time.TotalHours))));
        }

        if (record.Playtime.Count == 0)
            _playtime.AddChild(Note(Loc.GetString("wg-player-panel-none")));

        _timeline.RemoveAllChildren();
        foreach (var entry in record.Timeline)
        {
            _timeline.AddChild(TimelineLine(entry));
        }

        if (record.Timeline.Count == 0)
            _timeline.AddChild(Note(Loc.GetString("wg-player-panel-none")));
    }

    /// <summary>The log entries the viewer asked for. They stay until they ask again or open somebody else.</summary>
    private void ShowLogs(List<WGPlayerPanelLogEntry> logs)
    {
        _logs.RemoveAllChildren();
        foreach (var log in logs)
        {
            _logs.AddChild(Line(log.When.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture), log.Text));
        }

        if (logs.Count == 0)
            _logs.AddChild(Note(Loc.GetString("wg-player-panel-none")));
    }

    private void SaveHandover()
    {
        if (Allowed("SetHandover"))
            Run("SetHandover", SubmitHandover());
    }

    private WGPlayerPanelArgs SubmitHandover()
    {
        _submittedHandover = _handover.Text;
        return new WGPlayerPanelTextArgs(_handover.Text);
    }

    /// <summary>Entries with their date and author; what the viewer may not see says so.</summary>
    private static void Fill(BoxContainer box, List<WGPlayerPanelRecordEntry>? entries, int total)
    {
        box.RemoveAllChildren();
        if (entries == null)
        {
            box.AddChild(Note(Loc.GetString("wg-player-panel-hidden")));
            return;
        }

        foreach (var entry in entries)
        {
            var text = entry.By.Length > 0
                ? Loc.GetString("wg-player-panel-entry-by", ("text", entry.Text), ("by", entry.By))
                : entry.Text;
            if (!entry.Running)
                text = Loc.GetString("wg-player-panel-entry-over", ("text", text));

            box.AddChild(Line(entry.When.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), text));
        }

        if (entries.Count == 0)
            box.AddChild(Note(Loc.GetString("wg-player-panel-none")));
        else if (total > entries.Count)
            box.AddChild(Note(Loc.GetString("wg-player-panel-more", ("count", total - entries.Count))));
    }

    private static BoxContainer TimelineLine(WGPlayerPanelTimelineEntry entry)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, HorizontalExpand = true };
        row.AddChild(new Label
        {
            Text = entry.Time.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture),
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            VerticalAlignment = VAlignment.Top,
        });
        var icon = WGFontAwesome.Label(entry.Kind switch
        {
            WGPlayerPanelMoment.Joined => "arrow-right-to-bracket",
            WGPlayerPanelMoment.Left => "arrow-right-from-bracket",
            WGPlayerPanelMoment.Died => "skull",
            WGPlayerPanelMoment.Revived => "heart-pulse",
            WGPlayerPanelMoment.Ship => "rocket",
            WGPlayerPanelMoment.Staff => "user-shield",
            _ => "user",
        }, 11);
        icon.SetWidth = 18;
        icon.VerticalAlignment = VAlignment.Top;
        row.AddChild(icon);
        row.AddChild(Text(Loc.GetString($"wg-player-panel-moment-{entry.Kind.ToString().ToLowerInvariant()}-line", ("text", entry.Text))));
        return row;
    }

    private static BoxContainer Stack()
    {
        return new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3, HorizontalExpand = true };
    }
}
