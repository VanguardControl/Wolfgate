using System.Linq;
using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.PersonalFiles;
using Content.Shared._WG.Reckoning;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client._WG.PersonalFiles.UI;

/// <summary>The character a file is written for, as it stands in the creator.</summary>
/// <param name="Company">The company of the job they would join with, which decides whose file it is.</param>
/// <param name="Title">What they are known to do.</param>
/// <param name="Doll">Their body in the creator, for the photo.</param>
public sealed record WGFileCharacter(HumanoidCharacterProfile Profile, string? Company, string Title, EntityUid Doll);

/// <summary>The pages of the Records tab.</summary>
public enum WGFilePage : byte
{
    Personnel,
    Medical,
    Security,
    Private,
    WhoHasIt,
    EmergencyCard,
    Preview,
}

/// <summary>
/// The Records tab of the character creator: a page for each part of the personal file, who holds it, the emergency card and a
/// preview. It edits <see cref="File"/>; the creator saves it with the character.
/// </summary>
public sealed partial class WGPersonalFileEditor : BoxContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Who the preview can be read as.</summary>
    public enum Viewer : byte
    {
        Stranger,
        Doctor,
        Officer,
        OtherOfficer,
    }

    private const float TextHeight = 110f;
    private const float PrivateHeight = 180f;

    private readonly RichTextLabel _intro = new() { HorizontalExpand = true };
    private readonly RichTextLabel _notice = new() { HorizontalExpand = true, Visible = false, StyleClasses = { StyleWolfgate.StyleClassCreatorWarning } };
    private readonly BoxContainer _content = new() { Orientation = LayoutOrientation.Vertical, VerticalExpand = true, SeparationOverride = 8, Visible = false };
    private readonly Dictionary<WGFilePage, Button> _tabs = new();
    private readonly Dictionary<WGFilePage, BoxContainer> _pages = new();
    private readonly Dictionary<Viewer, Button> _viewers = new();
    private readonly ScrollContainer _scroll;
    private readonly List<WGFilePromptField> _prompts = new();
    private readonly Dictionary<WGFileKind, WGFileTextBox> _texts = new();
    private readonly List<Action<bool>> _editables = new();
    private readonly BoxContainer _facts = Stack(4);
    private readonly BoxContainer _who = Stack(6);
    private readonly BoxContainer _cardTicks = Stack(4);
    private readonly BoxContainer _card = Stack(4);
    private readonly BoxContainer _preview = Stack(8);
    private readonly RichTextLabel _privateNote = new() { HorizontalExpand = true };
    private readonly CheckBox _exportPrivate;
    private readonly Button _retry;
    private readonly WGFileFiller _filler = new();

    private WGFileCharacter? _character;
    private List<ProtoId<WGFileSidePrototype>> _oldSides = new();
    private Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>> _spoken = new();
    private string _languages = string.Empty;
    private bool _editable = true;
    private Viewer _viewer = Viewer.Doctor;

    /// <summary>The file as it is on the tab.</summary>
    public WGPersonalFileData File { get; private set; } = new();

    /// <summary>The page that is open.</summary>
    public WGFilePage Page { get; private set; }

    /// <summary>The player changed the file.</summary>
    public event Action? OnChanged;

    /// <summary>The player wants to try again after the file couldn't be read.</summary>
    public event Action? OnRetry;

    /// <summary>Whether the box that puts the Private part in an export is ticked.</summary>
    public bool ExportPrivate
    {
        get => _exportPrivate.Pressed;
        set => _exportPrivate.Pressed = value;
    }

    /// <summary>The line above the pages, or null, for tests.</summary>
    public string? Notice => _notice.Visible ? _notice.GetMessage() : null;

    /// <summary>The button of each page, for tests.</summary>
    public IReadOnlyDictionary<WGFilePage, Button> Tabs => _tabs;

    /// <summary>The records on the preview, for tests.</summary>
    public IEnumerable<WGFileRecordCard> PreviewRecords => _preview.Children.OfType<WGFileRecordCard>();

    /// <summary>The prompts' fields, for tests.</summary>
    public IReadOnlyList<WGFilePromptField> Prompts => _prompts;

    public WGPersonalFileEditor()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        HorizontalExpand = true;
        VerticalExpand = true;

        _exportPrivate = new CheckBox { Text = Loc.GetString("wg-file-tab-export-private") };

        _retry = new Button { Text = Loc.GetString("wg-file-tab-retry"), Visible = false, HorizontalAlignment = HAlignment.Left };
        _retry.OnPressed += _ => OnRetry?.Invoke();

        var tabs = new WrapContainer { SeparationOverride = 3, CrossSeparationOverride = 3, HorizontalExpand = true };
        var pages = Stack(0);
        foreach (var page in new[] { WGFilePage.Personnel, WGFilePage.Medical, WGFilePage.Security, WGFilePage.Private, WGFilePage.WhoHasIt, WGFilePage.EmergencyCard, WGFilePage.Preview })
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-file-page-{page.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => Open(page);
            _tabs[page] = button;
            tabs.AddChild(button);

            var box = Build(page);
            box.Visible = false;
            _pages[page] = box;
            pages.AddChild(box);
        }

        _scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Children = { pages } };
        _content.AddChild(tabs);
        _content.AddChild(_scroll);
        AddChild(_intro);
        AddChild(_notice);
        AddChild(_retry);
        AddChild(_content);
        Open(WGFilePage.Personnel);
    }

    /// <summary>Shows that the file is on its way.</summary>
    public void ShowLoading()
    {
        _content.Visible = false;
        _retry.Visible = false;
        ShowNotice(Loc.GetString("wg-file-tab-loading"));
    }

    /// <summary>Shows why there is no file to edit, with a way to try again.</summary>
    public void ShowFailure(WGPersonalFileResult result)
    {
        _content.Visible = false;
        ShowNotice(Reason(result));
        _retry.Visible = result is not (WGPersonalFileResult.Off or WGPersonalFileResult.NotStored);
    }

    /// <summary>Shows a file to edit, or to read if staff stopped the player from writing.</summary>
    public void ShowFile(WGPersonalFileData file, WGFileCharacter character, List<ProtoId<WGFileSidePrototype>> oldSides,
        Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>> spoken, bool locked)
    {
        File = file.Clone();
        _filler.Clear();
        _oldSides = oldSides;
        _spoken = spoken;
        _editable = !locked;
        foreach (var set in _editables)
        {
            set(_editable);
        }

        ShowNotice(locked ? Reason(WGPersonalFileResult.Locked) : null);
        _retry.Visible = false;
        _content.Visible = true;
        ShowCharacter(character);
    }

    /// <summary>Follows a change of the character while the tab is open.</summary>
    public void ShowCharacter(WGFileCharacter character)
    {
        _character = character;
        _languages = WGPersonalFileFacts.Languages(character.Profile, _spoken, _proto);
        Refresh();
    }

    /// <summary>Closes what was opened for the character shown.</summary>
    public void CloseWindows()
    {
        foreach (var text in _texts.Values)
        {
            text.CloseColors();
        }
    }

    /// <summary>Says something above the pages, or nothing with null.</summary>
    public void ShowNotice(string? text)
    {
        _notice.Visible = text != null;
        if (text != null)
            _notice.SetMessage(text);
    }

    /// <summary>A line about why a file wasn't read or saved.</summary>
    public static string Reason(WGPersonalFileResult result)
    {
        return Loc.GetString(result switch
        {
            WGPersonalFileResult.Off => "wg-file-tab-off",
            WGPersonalFileResult.NotStored => "wg-file-tab-guest",
            WGPersonalFileResult.Locked => "wg-file-tab-locked",
            WGPersonalFileResult.TooFast => "wg-file-tab-too-fast",
            _ => "wg-file-tab-failed",
        });
    }

    /// <summary>Opens a page. The ones that show the file are drawn anew.</summary>
    public void Open(WGFilePage page)
    {
        Page = page;
        Light(_tabs, page);
        foreach (var (other, box) in _pages)
        {
            box.Visible = other == page;
        }

        _scroll.VScrollTarget = 0;
        Refresh();
    }

    /// <summary>Reads the preview as somebody.</summary>
    public void ReadAs(Viewer viewer)
    {
        _viewer = viewer;
        Light(_viewers, viewer);
        ShowPreview();
    }

    /// <summary>Fills the empty prompts of the open page, and those it filled before with something else.</summary>
    public void FillIn()
    {
        if (_character == null || KindOf(Page) is not { } kind || !_filler.Fill(File, WGFilePromptPrototype.Of(kind, _proto), Background(), _random))
            return;

        ShowPrompts();
        OnChanged?.Invoke();
    }

    private BoxContainer Build(WGFilePage page)
    {
        var box = Stack(10);
        switch (page)
        {
            case WGFilePage.Personnel:
                BuildPart(box, WGFileKind.Personnel);
                break;
            case WGFilePage.Medical:
                box.AddChild(Card(Heading("wg-file-facts-title"), Note("wg-file-facts-help"), _facts));
                BuildPart(box, WGFileKind.Medical);
                break;
            case WGFilePage.Security:
                BuildPart(box, WGFileKind.Security);
                break;
            case WGFilePage.Private:
                var text = TextBox(WGFileKind.Private, Loc.GetString("wg-file-page-private"), PrivateHeight);
                box.AddChild(Card(text, _privateNote, _exportPrivate, Note("wg-file-tab-export-private-why")));
                break;
            case WGFilePage.WhoHasIt:
                box.AddChild(Card(Heading("wg-file-page-whohasit"), Note("wg-file-who-help"), _who));
                break;
            case WGFilePage.EmergencyCard:
                box.AddChild(Card(Heading("wg-file-page-emergencycard"), Note("wg-file-card-help"), new WGFileColumns { Children = { _cardTicks, _card } }));
                break;
            case WGFilePage.Preview:
                box.AddChild(Card(Heading("wg-file-page-preview"), Viewers(), _preview));
                break;
        }

        return box;
    }

    /// <summary>A part's prompts and its free text.</summary>
    private void BuildPart(BoxContainer box, WGFileKind kind)
    {
        var fill = new Button { Text = Loc.GetString("wg-file-fill"), ToolTip = Loc.GetString("wg-file-fill-tooltip"), HorizontalAlignment = HAlignment.Left };
        fill.OnPressed += _ => FillIn();
        _editables.Add(on => fill.Disabled = !on);

        var columns = new WGFileColumns();
        foreach (var prompt in WGFilePromptPrototype.Of(kind, _proto))
        {
            var field = new WGFilePromptField(prompt, () => prompt.SuggestionsFor(Background()));
            field.OnAnswered += answer => Answer(prompt, answer);
            _editables.Add(field.SetEditable);
            _prompts.Add(field);
            columns.AddChild(field);
        }

        box.AddChild(Card(fill, columns));
        box.AddChild(Card(TextBox(kind, Loc.GetString("wg-file-own-words"), TextHeight)));
    }

    private WGFileTextBox TextBox(WGFileKind kind, string title, float height)
    {
        var text = new WGFileTextBox(title, _cfg.GetCVar(WGPersonalFileCVars.MaxLength), height);
        text.OnTyped += typed =>
        {
            if (string.IsNullOrWhiteSpace(typed))
                File.Texts.Remove(kind);
            else
                File.Texts[kind] = typed;

            OnChanged?.Invoke();
        };
        _editables.Add(text.SetEditable);
        _texts[kind] = text;
        return text;
    }

    private Control Viewers()
    {
        var row = new WrapContainer { SeparationOverride = 3, CrossSeparationOverride = 3 };
        foreach (var viewer in new[] { Viewer.Stranger, Viewer.Doctor, Viewer.Officer, Viewer.OtherOfficer })
        {
            var button = new Button
            {
                Text = Loc.GetString($"wg-file-viewer-{viewer.ToString().ToLowerInvariant()}"),
                ToggleMode = true,
                Pressed = viewer == _viewer,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ => ReadAs(viewer);
            _viewers[viewer] = button;
            row.AddChild(button);
        }

        return row;
    }

    private void Answer(WGFilePromptPrototype prompt, string answer)
    {
        // What the file would say anyway isn't worth keeping: it follows the character that way.
        if (string.IsNullOrWhiteSpace(answer) || prompt.Languages && answer == _languages)
            File.Answers.Remove(prompt.ID);
        else
            File.Answers[prompt.ID] = answer;

        OnChanged?.Invoke();
    }

    private void Refresh()
    {
        if (_character is not { } character)
            return;

        var home = WGFileSidePrototype.For(character.Company, _proto);
        var calendar = home != null && _proto.TryIndex(home.Reckoning, out var reckoning)
            ? Loc.GetString("wg-file-tab-year", ("side", Loc.GetString(home.Name)), ("year", reckoning.Year.ToString()))
            : string.Empty;
        _intro.SetMessage(string.Join(" ", new List<string> { Loc.GetString("wg-file-tab-intro"), calendar }).Trim());

        switch (Page)
        {
            case WGFilePage.Personnel:
            case WGFilePage.Medical:
            case WGFilePage.Security:
                ShowPrompts();
                break;
            case WGFilePage.Private:
                _privateNote.SetMessage(Loc.GetString(_cfg.GetCVar(WGPersonalFileCVars.StaffPrivate) ? "wg-file-private-staff" : "wg-file-private-nobody"));
                break;
            case WGFilePage.WhoHasIt:
                ShowSides(home);
                break;
            case WGFilePage.EmergencyCard:
                ShowCardTicks();
                ShowCard();
                break;
            case WGFilePage.Preview:
                ShowPreview();
                break;
        }

        if (Page == WGFilePage.Medical)
            ShowFacts();

        foreach (var (kind, text) in _texts)
        {
            text.Show(File.Texts.GetValueOrDefault(kind, string.Empty));
        }
    }

    private void ShowPrompts()
    {
        foreach (var field in _prompts)
        {
            field.Show(File.Answers.TryGetValue(field.Prompt.ID, out var answer) ? answer : field.Prompt.Languages ? _languages : string.Empty);
        }
    }

    private void ShowFacts()
    {
        _facts.RemoveAllChildren();
        var truths = WGPersonalFileFacts.Truths(_character!.Profile, _proto);
        foreach (var fact in WGPersonalFileRules.Facts)
        {
            if (truths.TryGetValue(fact, out var truth))
                _facts.AddChild(FactRow(fact, truth));
        }
    }

    /// <summary>A fact, what is true of it, and the choice of what the file says.</summary>
    private Control FactRow(WGFileFact fact, string truth)
    {
        var stated = File.Stated(fact);
        var words = new LineEdit
        {
            Text = stated.Words,
            PlaceHolder = Loc.GetString("wg-file-fact-words"),
            Visible = stated.Statement == WGFactStatement.False,
            Editable = _editable,
            HorizontalExpand = true,
            IsValid = text => text.Length <= WGPersonalFileRules.MaxFactWords,
        };
        words.OnTextChanged += args =>
        {
            File.State(fact, WGFactStatement.False, args.Text);
            OnChanged?.Invoke();
        };

        var choices = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 3 };
        var buttons = new Dictionary<WGFactStatement, Button>();
        foreach (var statement in new[] { WGFactStatement.OnFile, WGFactStatement.LeftOut, WGFactStatement.False })
        {
            var button = new Button
            {
                Text = WGFileNames.Statement(statement),
                ToggleMode = true,
                Pressed = stated.Statement == statement,
                Disabled = !_editable,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            button.OnPressed += _ =>
            {
                Light(buttons, statement);
                words.Visible = statement == WGFactStatement.False;
                File.State(fact, statement, statement == WGFactStatement.False ? words.Text : string.Empty);
                OnChanged?.Invoke();
            };
            buttons[statement] = button;
            choices.AddChild(button);
        }

        var value = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        value.SetMessage(truth);
        var name = new Label
        {
            Text = WGFileNames.Fact(fact),
            SetWidth = 84,
            StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
        };
        if (fact == WGFileFact.Secrets)
        {
            name.ToolTip = Loc.GetString("wg-file-fact-secrets-tooltip");
            name.MouseFilter = MouseFilterMode.Pass;
        }

        return new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 3,
            Children =
            {
                new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Children = { name, value } },
                choices,
                words,
            },
        };
    }

    private void ShowSides(WGFileSidePrototype? home)
    {
        _who.RemoveAllChildren();
        if (home == null)
            _who.AddChild(Note("wg-file-who-nobody"));

        foreach (var side in WGFileSidePrototype.All(_proto))
        {
            var id = new ProtoId<WGFileSidePrototype>(side.ID);
            var own = side == home;
            var old = !own && _oldSides.Contains(id);
            var name = Loc.GetString(side.Name);
            var note = own ? side.Fallback && WGFileSidePrototype.Listing(_character!.Company, _proto) == null ? "wg-file-who-vagrants" : null
                : old ? "wg-file-who-old"
                : File.Sides.Contains(id) ? "wg-file-who-added"
                : null;
            var box = new CheckBox
            {
                Text = own ? Loc.GetString("wg-file-who-own", ("side", name)) : name,
                Pressed = own || old || File.Sides.Contains(id),
                Disabled = own || old || !_editable,
            };
            box.OnToggled += args =>
            {
                if (args.Pressed)
                    File.Sides.Add(id);
                else
                    File.Sides.Remove(id);

                OnChanged?.Invoke();
                ShowSides(home);
            };
            _who.AddChild(box);
            if (note != null)
            {
                var line = Note(note);
                line.Margin = new Thickness(24, 0, 0, 0);
                _who.AddChild(line);
            }
        }
    }

    private void ShowCardTicks()
    {
        _cardTicks.RemoveAllChildren();
        foreach (var fact in WGPersonalFileRules.CardFacts)
        {
            Tick(WGFileNames.Fact(fact), File.CardFacts.Contains(fact), on =>
            {
                if (on)
                    File.CardFacts.Add(fact);
                else
                    File.CardFacts.Remove(fact);
            });
        }

        foreach (var kind in WGPersonalFileRules.Kinds)
        {
            foreach (var prompt in WGFilePromptPrototype.Of(kind, _proto).Where(prompt => prompt.Card))
            {
                Tick(Loc.GetString(prompt.Label), File.CardPrompts.Contains(prompt.ID), on =>
                {
                    if (on)
                        File.CardPrompts.Add(prompt.ID);
                    else
                        File.CardPrompts.Remove(prompt.ID);
                });
            }
        }

        void Tick(string text, bool on, Action<bool> changed)
        {
            var box = new CheckBox { Text = text, Pressed = on, Disabled = !_editable };
            box.OnToggled += args =>
            {
                changed(args.Pressed);
                OnChanged?.Invoke();
                ShowCard();
            };
            _cardTicks.AddChild(box);
        }
    }

    private void ShowCard()
    {
        _card.RemoveAllChildren();
        _card.AddChild(WGFileRecordCard.OfCard(WGFileViews.Card(Subject(), Written(), _proto), Home(), _proto, Photo()));
    }

    /// <summary>What the chosen reader would be sent, built by the code that the server sends it with.</summary>
    private void ShowPreview()
    {
        if (_character == null)
            return;

        _preview.RemoveAllChildren();
        var subject = Subject();
        _preview.AddChild(WGFileRecordCard.OfPublic(subject.Public, Home(), _proto, Photo()));
        foreach (var view in Views(_viewer))
        {
            _preview.AddChild(WGFileRecordCard.OfPart(view, _proto));
        }

        var others = subject.Public.FiledWith.Where(side => side != Home()).Select(side => Loc.GetString(_proto.Index(side).Name)).ToList();
        if (_viewer == Viewer.OtherOfficer)
        {
            _preview.AddChild(others.Count > 0
                ? Text(Loc.GetString("wg-file-preview-other-copy", ("sides", string.Join(", ", others))))
                : Note("wg-file-preview-other"));
        }
        else if (_viewer == Viewer.Stranger)
        {
            _preview.AddChild(Note("wg-file-preview-stranger"));
        }
        else if (Home() == null)
        {
            _preview.AddChild(Note("wg-file-who-nobody"));
        }
    }

    /// <summary>The parts a reader would be sent of the file as it is on the tab.</summary>
    public List<WGFileView> Views(Viewer viewer)
    {
        var views = new List<WGFileView>();
        var subject = Subject();
        var holders = subject.Public.FiledWith;
        var side = viewer == Viewer.OtherOfficer ? holders.Where(holder => holder != Home()).Select(holder => (ProtoId<WGFileSidePrototype>?) holder).FirstOrDefault() : Home();
        if (side is not { } keeper)
            return views;

        var role = viewer switch
        {
            Viewer.Doctor => WGFileRole.Doctor,
            Viewer.Officer or Viewer.OtherOfficer => WGFileRole.Officer,
            _ => WGFileRole.Stranger,
        };
        var written = Written();
        WGPersonalFileRules.TakePrivate(written, _proto);
        foreach (var kind in WGPersonalFileRules.Kinds)
        {
            var reading = WGFileReaders.Reading(role, kind);
            if (reading == WGFileReading.Yes)
                views.Add(WGFileViews.Build(subject, written, kind, keeper, reading, new List<WGFileEntryView>(), _proto));
        }

        return views;
    }

    /// <summary>The file as the server would keep it.</summary>
    private WGPersonalFileData Written()
    {
        return WGPersonalFileRules.Clean(File, _proto, _cfg.GetCVar(WGPersonalFileCVars.MaxLength));
    }

    private WGFileSubject Subject()
    {
        var character = _character!;
        return WGFileSubject.Of(character.Profile, 0, character.Profile.Name, character.Title,
            WGFileSubject.Holders(Home(), File.Sides, _oldSides, _proto), _languages, _proto);
    }

    private ProtoId<WGFileSidePrototype>? Home()
    {
        return WGFileSidePrototype.For(_character?.Company, _proto) is { } home ? new ProtoId<WGFileSidePrototype>(home.ID) : (ProtoId<WGFileSidePrototype>?) null;
    }

    private WGFileBackground Background()
    {
        return _character is { } character ? WGFileBackground.Of(character.Profile.Species, character.Company, _proto) : default;
    }

    private Control? Photo()
    {
        if (_character is not { Doll.Valid: true } character)
            return null;

        var view = new SpriteView
        {
            OverrideDirection = Direction.South,
            Scale = new Vector2(2, 2),
            Stretch = SpriteView.StretchMode.Fit,
            SetSize = new Vector2(62, 78),
        };
        view.SetEntity(character.Doll);
        return view;
    }

    /// <summary>
    /// Lights one button of a set. A <see cref="ButtonGroup"/> can't do it: a button leaves its group when the creator is closed, and
    /// isn't in it when the creator is opened again.
    /// </summary>
    private static void Light<T>(Dictionary<T, Button> buttons, T chosen) where T : struct, Enum
    {
        foreach (var (choice, button) in buttons)
        {
            button.Pressed = EqualityComparer<T>.Default.Equals(choice, chosen);
        }
    }

    private static WGFileKind? KindOf(WGFilePage page)
    {
        return page switch
        {
            WGFilePage.Personnel => WGFileKind.Personnel,
            WGFilePage.Medical => WGFileKind.Medical,
            WGFilePage.Security => WGFileKind.Security,
            _ => null,
        };
    }

    private static BoxContainer Stack(int separation)
    {
        return new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = separation, HorizontalExpand = true };
    }

    private static PanelContainer Card(params Control[] children)
    {
        var stack = Stack(6);
        foreach (var child in children)
        {
            stack.AddChild(child);
        }

        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, HorizontalExpand = true, Children = { stack } };
    }

    private static Label Heading(string text)
    {
        return new Label { Text = Loc.GetString(text), StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
    }

    /// <summary>A line of explanation, dimmer than the rest in either skin.</summary>
    private static RichTextLabel Note(string text)
    {
        return Text(Loc.GetString(text));
    }

    private static RichTextLabel Text(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true, Modulate = Color.White.WithAlpha(0.75f) };
        label.SetMessage(text);
        return label;
    }
}
