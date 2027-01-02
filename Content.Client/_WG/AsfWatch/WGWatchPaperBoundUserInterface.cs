using System.Numerics;
using Content.Client.Paper.UI;
using Content.Shared.Paper;
using Content.Shared._WG.AsfWatch;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Content.Shared.Paper.PaperComponent;
using static Content.Client._WG.AsfWatch.WGWatchSurface;

namespace Content.Client._WG.AsfWatch;

/// <summary>A loose book has its own paper contents and never receives the station's private journal.</summary>
[UsedImplicitly]
public sealed class WGWatchPaperBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGWatchPaperWindow? _volume;
    private PaperWindow? _editor;

    protected override void Open()
    {
        base.Open();
        _volume = this.CreateWindow<WGWatchPaperWindow>();
        _editor = this.CreateDisposableControl<PaperWindow>();
        _volume.OnClose += _editor.Close;
        if (EntMan.TryGetComponent<PaperComponent>(Owner, out var paper))
            _editor.MaxInputLength=paper.ContentSize;
        if (EntMan.TryGetComponent<PaperVisualsComponent>(Owner, out var visuals))
            _editor.InitVisuals(Owner,visuals);
        _editor.OnSaved += text =>
        {
            SendMessage(new PaperInputTextMessage(text));
            _editor.Close();
        };
        if (State is PaperBoundUserInterfaceState content)
            Show(content);
    }

    private void Show(PaperBoundUserInterfaceState state)
    {
        _editor?.Populate(state);
        _volume?.Display(state.Text,()=>_editor?.OpenCentered());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is PaperBoundUserInterfaceState paper)
            Show(paper);
    }
}

/// <summary>Reading spread for the portable item. Editing and stamps stay with the native paper system.</summary>
public sealed class WGWatchPaperWindow : BaseWindow
{
    private readonly WGWatchBookView _view = new();
    private readonly WGWatchSurface _page = new();

    public WGWatchPaperWindow()
    {
        var size = new Vector2(1082,718);
        SetSize=Vector2.Min(size,Vector2.Max(new Vector2(480,380), IoCManager.Resolve<IUserInterfaceManager>().WindowRoot.Size-new Vector2(12)));
        var scroll = new ScrollContainer { HScrollEnabled = true };
        AddChild(scroll);
        scroll.AddChild(_page);
        _page.SetSize=_page.MinSize=size;
        MouseFilter=MouseFilterMode.Stop;
        Resizable=false;
    }

    internal void Display(string text,Action edit)
    {
        var lines=new List<WGWatchEntry>();
        foreach (var line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries))
            for(var i=0;i<line.Length;i+=85)
                lines.Add(new WGWatchEntry {Kind=L("entry-note"),Detail=line.Substring(i,Math.Min(85,line.Length-i))});
        void Show()
        {
            _page.RemoveAllChildren();
            _page.Fill(0,0,1082,718,"#17141f");
            _view.Render(_page,11,11,lines.ToArray(),"","","",null,Close,Show,edit);
        }
        Show();
    }
}
