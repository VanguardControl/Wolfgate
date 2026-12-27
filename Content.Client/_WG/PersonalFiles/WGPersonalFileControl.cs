using System.Globalization;
using Content.Client._WG.PersonalFiles.UI;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.PersonalFiles;

/// <summary>The Files tab of the Player Panel. Texts are shown as they were typed, without their formatting.</summary>
public sealed partial class WGPersonalFileControl : WGPlayerPanelSectionControl
{
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly BoxContainer _files = WGPlayerPanelParts.Stack(8);
    private readonly RichTextLabel _state = Note(string.Empty);
    private Button? _lock;
    private Button? _unlock;
    private bool _locked;

    public override string Id => "PersonalFiles";

    protected override void Build()
    {
        IoCManager.InjectDependencies(this);
        _lock = ActionButton("Lock");
        _unlock = ActionButton("Unlock");
        var writing = Block(Loc.GetString("wg-file-panel-writing"), _lock, _unlock);
        writing.AddChild(_state);
        AddChild(writing);
        AddChild(_files);
        ShowLock();
    }

    protected override void ViewChanged()
    {
        ShowLock();
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGPersonalFilePanelData files)
            return;

        _locked = files.Locked;
        ShowLock();
        _files.RemoveAllChildren();
        foreach (var character in files.Characters)
        {
            _files.AddChild(Character(character));
        }

        if (files.Characters.Count == 0)
            _files.AddChild(Note(Loc.GetString("wg-file-panel-no-characters")));

        var history = Block(Loc.GetString("wg-file-panel-history"));
        var lines = new WGPanelLines(2, WGPlayerPanelSizes.Date);
        foreach (var log in files.History)
        {
            lines.AddChild(WGPlayerPanelParts.TimeLine(Day(log.When), log.Text));
        }

        history.AddChild(files.History.Count > 0 ? lines : Note(Loc.GetString("wg-player-panel-none")));
        _files.AddChild(history);
    }

    /// <summary>Only the one of the two that would change something.</summary>
    private void ShowLock()
    {
        if (_lock != null)
            _lock.Visible = !_locked && Listed("Lock");

        if (_unlock != null)
            _unlock.Visible = _locked && Listed("Unlock");

        WGPlayerPanelParts.SetRich(_state, Loc.GetString(_locked ? "wg-file-panel-state-locked" : "wg-file-panel-state-open"));
    }

    private WGPanelBlock Character(WGPersonalFilePanelCharacter character)
    {
        var block = Block(Loc.GetString("wg-file-panel-character", ("name", character.Name), ("slot", character.Slot + 1)));
        var file = character.File;
        var empty = true;
        foreach (var kind in WGPersonalFileRules.Kinds)
        {
            foreach (var prompt in WGFilePromptPrototype.Of(kind, _proto))
            {
                if (file.Answers.TryGetValue(prompt.ID, out var answer))
                    Add(WGFileTextRef.Of(new ProtoId<WGFilePromptPrototype>(prompt.ID)), $"{PartName(kind)}: {Loc.GetString(prompt.Label)}", answer);
            }

            if (file.Texts.TryGetValue(kind, out var text))
                Add(WGFileTextRef.Of(kind), PartName(kind), text);
        }

        foreach (var fact in WGPersonalFileRules.Facts)
        {
            var stated = file.Stated(fact);
            if (stated.Statement == WGFactStatement.False)
                Add(WGFileTextRef.Of(fact), Loc.GetString("wg-file-panel-false", ("fact", Loc.GetString(WGFileRecordCard.FactName(fact)))), stated.Words);
        }

        if (character.PrivateHidden)
            block.AddChild(Note(Loc.GetString("wg-file-panel-private-hidden")));
        else if (empty)
            block.AddChild(Note(Loc.GetString("wg-file-nothing")));

        foreach (var entry in character.Entries)
        {
            block.AddChild(Entry(entry));
        }

        return block;

        void Add(WGFileTextRef text, string name, string value)
        {
            empty = false;
            block.AddChild(Row(name, value, RowButton("RemoveText", "wg-file-panel-remove", "wg-file-panel-remove-warning", new WGPersonalFileTextArgs(character.ProfileId, text))));
        }
    }

    private Control Entry(WGPersonalFilePanelEntry entry)
    {
        var side = _proto.TryIndex(entry.Side, out var keeper) ? Loc.GetString(keeper.Name) : entry.Side.Id;
        var name = Loc.GetString("wg-file-panel-entry",
            ("kind", Loc.GetString($"wg-file-entry-{entry.Kind.ToString().ToLowerInvariant()}")),
            ("side", side),
            ("date", Day(entry.Written)),
            ("signed", entry.Signed),
            ("account", entry.Account.Length > 0 ? entry.Account : Loc.GetString("wg-file-panel-nobody")),
            ("state", Loc.GetString(entry.Forged ? "wg-file-panel-forged" : $"wg-file-panel-state-{entry.State.ToString().ToLowerInvariant()}")));
        var args = new WGPersonalFileEntryArgs(entry.Id);
        var gone = entry.State is WGFileEntryState.Dropped or WGFileEntryState.Removed;
        return Row(name, entry.Text, gone
            ? RowButton("RestoreEntry", "wg-file-panel-restore-entry", null, args)
            : RowButton("RemoveEntry", "wg-file-panel-remove-entry", null, args));
    }

    /// <summary>A button for one text. The list is drawn anew for each answer, so it isn't one of the section's lasting buttons.</summary>
    private Button RowButton(string action, string text, string? warning, WGPlayerPanelArgs args)
    {
        var button = MakeButton(Loc.GetString(text), warning == null ? null : Loc.GetString(warning), confirmed => Run(action, args, confirmed));
        button.Visible = Listed(action);
        button.VerticalAlignment = VAlignment.Top;
        if (!Allowed(action))
            WGPlayerPanelParts.SetOff(button, true);

        return button;
    }

    private static Control Row(string name, string value, Button button)
    {
        var texts = WGPlayerPanelParts.Stack(0);
        texts.HorizontalExpand = true;
        texts.AddChild(Small(name));
        texts.AddChild(Text(value));
        var row = WGPlayerPanelParts.Side(8, texts, button);
        row.HorizontalExpand = true;
        return row;
    }

    private static string PartName(WGFileKind kind)
    {
        return Loc.GetString($"wg-file-page-{kind.ToString().ToLowerInvariant()}");
    }

    private static string Day(DateTime time)
    {
        return time.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
