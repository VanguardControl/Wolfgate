using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Resources;
using Content.Shared._WG.Psionics.Academy;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Deck = Content.Client._WG.CombatConsole.WGInstrumentTheme;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>
/// The Espers' register at Lab Control: the names on the left, one file on the right. The desk sends each reader their own,
/// so the page only keeps what is being looked for and what is being written.
/// </summary>
public sealed class WGEsperRegisterPage : BoxContainer
{
    private static Color Dim => Deck.Skin.TextMuted;
    private static Color Good => Deck.Skin.Good;
    private static Color Warn => Deck.Skin.Caution;
    private static Color Bad => Deck.Skin.Danger;

    /// <summary>Raised with a message for the console.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly BoxContainer _names = Deck.Column();
    private readonly BoxContainer _file = Deck.Column();
    private readonly Label _empty = new() { FontColorOverride = Dim };

    private readonly Label _name = Heading(18);
    private readonly Label _about = new() { FontColorOverride = Dim };
    private readonly Label _certificate = Heading(14);
    private readonly RichTextLabel _held = new();
    private readonly RichTextLabel _entry = new();
    private readonly RichTextLabel _charged = new();
    private readonly WGWarnButton _strike = new() { HorizontalAlignment = HAlignment.Left, MinWidth = 200 };
    private readonly Dictionary<WGEsperProof, (Label Tick, Label Name, Label Day)> _proofs = new();
    private readonly Button _sign = new() { HorizontalExpand = true };
    private readonly Button _print = new() { HorizontalExpand = true };
    private readonly RichTextLabel _why = new();
    private readonly BoxContainer _askRow = Deck.Row();
    private readonly LineEdit _reason = new() { HorizontalExpand = true };
    private readonly WGWarnButton _ask = new() { MinWidth = 180 };
    private readonly BoxContainer _answer = Deck.Column();
    private readonly RichTextLabel _asked = new();
    private readonly WGWarnButton _agree = new() { HorizontalExpand = true };
    private readonly Button _refuse = new() { HorizontalExpand = true };

    private List<WGEsperFileRow> _rows = new();
    private int _more;
    private int _open;
    private WGEsperFileView? _view;

    public WGEsperRegisterPage()
    {
        SeparationOverride = 6;
        VerticalExpand = true;
        HorizontalExpand = true;

        _search.PlaceHolder = Loc.GetString("wg-esper-register-search");
        _search.IsValid = text => text.Length <= WGEsperRegisterOpenMessage.MaxSearch;
        _search.OnTextChanged += _ => Turn();
        var list = Deck.Column(_search, Deck.Scroll(_names));
        list.VerticalExpand = true;
        var left = Deck.Panel("wg-esper-register-heading", list, true, padding: 8);
        left.HorizontalExpand = false;
        left.SetWidth = 330;
        AddChild(left);

        _file.SeparationOverride = 2;
        var scroll = Deck.Scroll(_file);
        scroll.ReserveScrollbarSpace = true;
        var page = Deck.Column(_empty, scroll);
        page.VerticalExpand = true;
        AddChild(Deck.Panel("wg-esper-register-file-heading", page, true, padding: 10));

        _file.AddChild(_name);
        _file.AddChild(_about);
        _file.AddChild(_certificate);
        _file.AddChild(_held);
        _file.AddChild(_entry);
        _file.AddChild(_charged);
        _file.AddChild(_strike);
        for (var certificate = WGEsperCertificate.Spark; certificate <= WGEsperCertificate.Radiant; certificate++)
        {
            _file.AddChild(new Label
            {
                Text = Loc.GetString(WGEsperCertificates.Key(certificate)),
                FontColorOverride = Deck.Accent,
                Margin = new Thickness(0, 6, 0, 0),
            });
            foreach (var proof in WGEsperCertificates.Needs(certificate))
            {
                _file.AddChild(ProofRow(proof));
            }
        }

        _file.AddChild(new Control { MinHeight = 6 });
        _file.AddChild(Deck.Row(_sign, _print));
        _file.AddChild(_why);
        _sign.OnPressed += _ => OnSend?.Invoke(new WGEsperRegisterSignMessage(_open));
        _print.Text = Loc.GetString("wg-esper-register-print");
        _print.OnPressed += _ => OnSend?.Invoke(new WGEsperRegisterPrintMessage(_open));

        _strike.Text = Loc.GetString("wg-esper-register-strike");
        _strike.Warning = Loc.GetString("wg-esper-register-strike-warning");
        _strike.OnConfirmed += _ => OnSend?.Invoke(new WGEsperRegisterStrikeMessage(_open));

        _reason.PlaceHolder = Loc.GetString("wg-esper-register-why");
        _reason.IsValid = text => text.Length <= WGEsperRegisterAskMessage.MaxWhy;
        _reason.OnTextChanged += _ => ShowAsk();
        _ask.Text = Loc.GetString("wg-esper-register-ask");
        _ask.Warning = Loc.GetString("wg-esper-register-ask-warning");
        _ask.OnConfirmed += _ =>
        {
            OnSend?.Invoke(new WGEsperRegisterAskMessage(_open, _reason.Text));
            _reason.Text = string.Empty;
        };
        _askRow.AddChild(_reason);
        _askRow.AddChild(_ask);
        _file.AddChild(_askRow);

        _agree.Text = Loc.GetString("wg-esper-register-agree");
        _agree.Warning = Loc.GetString("wg-esper-register-agree-warning");
        _agree.OnConfirmed += _ => OnSend?.Invoke(new WGEsperRegisterAnswerMessage(_open, true));
        _refuse.OnPressed += _ => OnSend?.Invoke(new WGEsperRegisterAnswerMessage(_open, false));
        _answer.AddChild(_asked);
        _answer.AddChild(Deck.Row(_agree, _refuse));
        _file.AddChild(_answer);
        ShowFile();
    }

    /// <summary>A line of the console's own lettering, bigger than the rest of the page.</summary>
    private static Label Heading(int size)
    {
        return new Label
        {
            FontOverride = IoCManager.Resolve<IResourceCache>().GetFont(Deck.Skin.MenuFonts, size),
            ClipText = true,
            StyleClasses = { "WgNativeStyle" },
        };
    }

    private Control ProofRow(WGEsperProof proof)
    {
        var tick = new Label { MinWidth = 18 };
        var name = new Label { Text = Loc.GetString(WGEsperCertificates.Key(proof)), HorizontalExpand = true };
        var day = new Label { FontColorOverride = Dim };
        _proofs[proof] = (tick, name, day);
        return Deck.Row(tick, name, day);
    }

    /// <summary>Asks the desk for whatever is open here.</summary>
    public void Turn()
    {
        Turn(_open);
    }

    /// <summary>Asks the desk for a file, or only for the names.</summary>
    public void Turn(int file)
    {
        if (_open != file)
            _reason.Text = string.Empty;
        _open = file;
        OnSend?.Invoke(new WGEsperRegisterOpenMessage(file, _search.Text));
    }

    public void Update(WGEsperRegisterMessage message)
    {
        if (!message.Cleared)
        {
            _rows.Clear();
            _view = null;
            _names.RemoveAllChildren();
            ShowFile();
            _empty.Text = Loc.GetString("wg-esper-register-closed");
            return;
        }

        if (message.Rows != null)
        {
            _rows = message.Rows;
            _more = message.More;
        }

        _view = message.Open;
        if (message.Rows != null)
            ShowNames();
        ShowFile();
    }

    private void ShowNames()
    {
        _names.RemoveAllChildren();
        if (_rows.Count == 0)
        {
            _names.AddChild(Line(Loc.GetString(_search.Text.Trim().Length == 0 ? "wg-esper-register-empty" : "wg-esper-register-not-found"), Dim));
            return;
        }

        bool? aboard = null;
        foreach (var row in _rows)
        {
            if (aboard != row.Aboard)
            {
                aboard = row.Aboard;
                _names.AddChild(new Label
                {
                    Text = Loc.GetString(row.Aboard ? "wg-esper-register-aboard" : "wg-esper-register-elsewhere"),
                    FontColorOverride = Deck.Accent,
                });
            }

            _names.AddChild(NameRow(row));
        }

        if (_more > 0)
            _names.AddChild(Line(Loc.GetString("wg-esper-register-more", ("count", _more)), Dim));
        Deck.Apply(_names);
    }

    private Control NameRow(WGEsperFileRow row)
    {
        var button = new Button { ToggleMode = true, Pressed = row.Id == _open, HorizontalExpand = true, MinHeight = 46 };
        var (note, colour) = row.Mark switch
        {
            WGEsperFileMark.Ready => (Loc.GetString("wg-esper-register-mark-ready"), Good),
            WGEsperFileMark.Asked => (Loc.GetString("wg-esper-register-mark-asked"), Warn),
            WGEsperFileMark.Withdrawn => (Loc.GetString("wg-esper-register-mark-withdrawn"), Bad),
            WGEsperFileMark.WrittenUp => (Loc.GetString("wg-esper-register-mark-writtenup"), Bad),
            _ => (Loc.GetString(WGEsperCertificates.Key(row.Certificate)), Dim),
        };
        var face = Deck.Column(
            new Label { Text = row.Name, ClipText = true, MouseFilter = MouseFilterMode.Ignore },
            new Label { Text = note, FontColorOverride = colour, MouseFilter = MouseFilterMode.Ignore });
        face.SeparationOverride = 0;
        face.MouseFilter = MouseFilterMode.Ignore;
        button.AddChild(face);
        button.OnPressed += _ => Turn(row.Id);
        return button;
    }

    private void ShowFile()
    {
        _file.Visible = _view != null;
        _empty.Visible = _view == null;
        _empty.Text = Loc.GetString("wg-esper-register-pick");
        foreach (var button in _names.Children.OfType<Button>().Zip(_rows))
        {
            button.First.Pressed = button.Second.Id == _open;
        }

        if (_view is not { } view)
            return;

        _name.Text = view.Name;
        _about.Text = $"{(view.Number > 0 ? WGEsperCertificates.Number(view.Number) : Loc.GetString("wg-esper-register-unread"))} · {view.Species}";
        _certificate.Text = Loc.GetString(WGEsperCertificates.Key(view.Certificate));
        _certificate.FontColorOverride = view.Certificate == WGEsperCertificate.None ? Dim : Good;
        Say(_held, view.Certificate switch
        {
            WGEsperCertificate.Astral => Loc.GetString("wg-esper-register-held-astral"),
            WGEsperCertificate.None => view.Withdrawn == string.Empty
                ? null
                : Loc.GetString("wg-esper-register-withdrawn", ("day", view.Withdrawn), ("handler", view.WithdrawnBy), ("envoy", view.WithdrawnWith)),
            _ => Loc.GetString("wg-esper-register-held", ("signer", view.Signer), ("day", view.Signed)),
        }, Dim);
        Say(_entry, view.Entry == string.Empty
            ? null
            : Loc.GetString("wg-esper-register-entry", ("handler", view.EntryBy), ("entry", view.Entry.Replace('\n', ' '))), Dim);
        Say(_charged, view.WrittenUp ? Loc.GetString("wg-esper-register-charged") : null, Bad);
        _strike.Visible = view.WrittenUp;
        _strike.Disabled = view.NoStrike != string.Empty;
        _strike.ToolTip = view.NoStrike == string.Empty ? null : view.NoStrike;

        var seen = view.Seen.ToDictionary(s => s.Proof, s => s.Day);
        foreach (var (proof, row) in _proofs)
        {
            var has = seen.TryGetValue(proof, out var day);
            row.Tick.Text = has ? "✓" : "·";
            row.Tick.FontColorOverride = has ? Good : Dim;
            row.Name.FontColorOverride = has ? null : Dim;
            row.Day.Text = day ?? string.Empty;
        }

        _sign.Text = view.Next == WGEsperCertificate.None
            ? Loc.GetString("wg-esper-register-sign-nothing")
            : Loc.GetString("wg-esper-register-sign", ("certificate", Loc.GetString(WGEsperCertificates.Key(view.Next))));
        _sign.Disabled = view.NoSign != string.Empty;
        _print.Disabled = view.NoPrint != string.Empty;
        _print.ToolTip = view.NoPrint == string.Empty ? null : view.NoPrint;
        Say(_why, view.NoSign == string.Empty ? null : view.NoSign, Dim);
        ShowAsk();
    }

    /// <summary>Asking for a certificate back, or answering somebody who has.</summary>
    private void ShowAsk()
    {
        if (_view is not { } view)
            return;

        var asked = view.AskedBy != string.Empty;
        _askRow.Visible = !asked && view.NoAsk == string.Empty;
        _ask.Disabled = _reason.Text.Trim().Length == 0;
        _answer.Visible = asked;
        if (!asked)
            return;

        Say(_asked, Loc.GetString("wg-esper-register-asked", ("handler", view.AskedBy), ("why", view.AskedWhy)), Warn);
        _agree.Visible = !view.AskedHere;
        _agree.Disabled = view.NoAgree != string.Empty;
        _refuse.Text = Loc.GetString(view.AskedHere ? "wg-esper-register-call-off" : "wg-esper-register-refuse");
        _refuse.Disabled = view.NoRefuse != string.Empty;
        _agree.ToolTip = view.NoAgree == string.Empty ? null : view.NoAgree;
    }

    /// <summary>Plain text, since it can hold what a player wrote. Nothing to say hides the line.</summary>
    private static void Say(RichTextLabel label, string? text, Color colour)
    {
        label.Visible = text != null;
        if (text != null)
            label.SetMessage(text, colour);
    }

    private static Control Line(string text, Color colour)
    {
        var line = new RichTextLabel { MaxWidth = 300 };
        line.SetMessage(text, colour);
        return line;
    }
}
