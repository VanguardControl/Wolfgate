using System.IO;
using System.Text;
using Content.Shared._WG.AsfWatch;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using static Content.Client._WG.AsfWatch.WGWatchSurface;
using static Robust.Client.UserInterface.StylesheetHelpers;
using static Robust.Client.UserInterface.Controls.Label.AlignMode;

namespace Content.Client._WG.AsfWatch;

/// <summary>Eight entries per spread. The officer can leave a signed note on the last right-hand page.</summary>
internal sealed class WGWatchBookView
{
    private int _spread = -1;
    private string _draft = "";
    private string _sent = "";
    private string _error = "";
    private LineEdit? _field;
    private bool _writing;

    internal void Latest() => _spread = -1;

    /// <summary>Notes whether the officer is writing, before the page is drawn again around a new entry.</summary>
    internal void KeepPen() => _writing = _field?.HasKeyboardFocus() == true;

    internal void Forget()
    {
        _draft = _sent = _error = "";
        Latest();
    }

    internal static void Lines(WGWatchSurface view, string text, int x, int y, int width, int max, string ink)
    {
        var font = Face("Plex",10);
        for (var line=0;line<max && text.Length>0;line++)
        {
            var used=0;
            var end=0;
            var space=0;
            foreach (var rune in text.EnumerateRunes())
            {
                used += font.GetCharMetrics(rune,1)?.Advance ?? 8;
                if (used>width-12)
                    break;
                end+=rune.Utf16SequenceLength;
                if (rune.Value == ' ')
                    space=end;
            }
            if (end < text.Length && space>0)
                end=space;
            var value=text[..end].TrimEnd();
            var rest=text[end..].TrimStart();
            if (line==max-1 && rest!="")
                value+="...";
            view.Type(value,x,y+line*18,width,19,ink,10);
            text=rest;
        }
    }

    internal void Render(WGWatchSurface page,int x,int y,WGWatchEntry[] records,string holder,string officer,string notice,
        Action<string>? add, Action close,Action refresh,Action? edit=null)
    {
        if (_sent!="" && records.Length>0 && records[^1].Author==officer && records[^1].Detail==_sent)
            _draft = _sent = "";
        var last=Math.Max(0,(records.Length-1)/8);
        var spread=_spread<0 ? last : Math.Min(_spread,last);
        var head = spread*8;
        var folio = spread*2+1;
        var pages = last*2+2;
        var face=page.Put(new WGWatchSurface(),x,y,1060,696);
        face.Print("folio",0,58,1060,636);
        face.Glyph("book-open",4,5,24,40,Brass);
        face.Type(L("book-title"),36,5,90,40,White,12,"PlexBold");
        face.Type(Loc.GetString("wg-watch-entry-count",("n",records.Length)),130,5,152,40,Grey,9,"Mono");
        void Turn(int move)
        {
            var at=spread+move;
            _spread=at>=last?-1:Math.Max(0,at);
            refresh();
        }
        face.Button("<",424,8,34,34,()=>Turn(-1),"#372b3e",spread==0?Plum:White);
        face.Type($"{folio:00} - {folio+1:00} / {pages:00}",463,6,134,38,White,10,"Mono",Center);
        face.Button(">",602,8,34,34,()=>Turn(1),"#372b3e",spread==last?Plum:White);
        if (edit!=null)
            face.Button(L("edit-paper"),725,8,130,34,edit);
        face.Button(L("export"),891,8,121,34,()=>Export(records,refresh),"#372b3e");
        face.Key(1020,8,36,34,close,L("close"),"#372b3e");
        face.Glyph("xmark",1020,8,36,34,White);
        var date = DateTime.UtcNow;
        var label = date.ToString("dd MMM").ToUpperInvariant()+"  ·  "+(date.Year+500);
        face.Type(label,244,83,251,23,Plum,8,"Mono",Right);
        face.Type(label,565,83,215,23,Plum,8,"Mono");
        for (var k=0;k<2;k++)
        {
            var left=49+k*516;
            var id=folio+k;
            face.Type(L("folio")+" "+id.ToString("00"),k==0?left:817,83,111,23,Plum,9,"Mono",k==0?Left:Right);
            face.Type($"{id:00} / {pages:00}",left+300,642,146,23,Plum,8,"Mono",Right);
            for (var row=0;row<4;row++)
            {
                var n=head+row+4*k;
                if (n>=records.Length)
                    break;
                var e=records[n];
                var top=201+69*row;
                face.Type(e.Time,left,top+5,70,23,Ink,10,"Mono");
                face.Type(e.Kind,left,top+31,69,21,"#5d4673",8,"PlexBold");
                Lines(face,e.Detail,left+81,top+5,365,2,Ink);
                face.Type("# "+(n+1).ToString("000"),left+81,top+42,84,22,"#8f7865",8,"Mono");
                face.Type(e.Author,left+176,top+38,268,28,"#384671",15,"Caveat",Right);
                face.Key(left,top,446,68,()=>{},e.Detail+"  ·  "+e.Author);
            }
        }
        face.Type(holder,50,551,316,48,"#263d70",21,"CaveatBold");
        face.Fill(51,597,278,1,"#c3ae91");
        var first=records.Length>head ? records[head].Time : "";
        face.Type(first+"    ·    "+L("ship-time"),50,606,293,23,Plum,8,"Mono");
        if (spread!=last)
            face.Button(L("latest"),701,537,202,34,()=>{Latest();refresh();},"#513561");
        else if (add!=null)
        {
            face.Glyph("pen",565,488,20,23,Plum,9);
            face.Type(L("note-label"),589,488,275,23,Plum,9,"PlexBold");
            face.Type(IoCManager.Resolve<IGameTiming>().CurTime.ToString(@"hh\:mm\:ss"),881,487,130,23,Ink,10,"Mono",Right);
            var note=face.Type(_draft==""?L("leave-note"):_draft,566,516,444,37,"#6c5c58",16,"Caveat");
            var field=_field=face.Put(new LineEdit
            {
                Text=_draft,Visible=false,IsValid=s=>s.Length<=100,
                Stylesheet=new Stylesheet(new StyleRule[]
                {
                    Element<LineEdit>()
                        .Prop(LineEdit.StylePropertyStyleBox,new StyleBoxEmpty())
                        .Prop("font",Face("Caveat",16))
                        .Prop("font-color",C("#364d76"))
                        .Prop(LineEdit.StylePropertyCursorColor,C("#364d76"))
                        .Prop(LineEdit.StylePropertySelectionColor,C("#d8c8e6")),
                }),
            },565,516,446,36);
            WGWatchKey? write=null;
            void Pen()
            {
                note.Visible=write!.Visible=false;
                field.Visible=true;
                field.CursorPosition=field.Text.Length;
                field.GrabKeyboardFocus();
            }
            write=face.Key(565,515,446,49,Pen,L("leave-note"));
            if (_writing)
                Pen();
            field.OnTextChanged+=ev=>_draft=ev.Text;
            void Sign()
            {
                if (string.IsNullOrWhiteSpace(_draft))
                {
                    Pen();
                    return;
                }
                _sent=_draft.Trim();
                field.ReleaseKeyboardFocus();
                add(_sent);
            }
            field.OnTextEntered += _=>Sign();
            face.Type(officer,567,563,278,42,"#364d76",15,"Caveat",Left);
            face.Button(L("sign"),883,566,128,34,Sign,"#563764","#fff3de");
        }
        else if (edit!=null)
            face.Button(L("edit-paper"),692,544,194,36,edit,"#543660");
        if (notice!="" || _error!="")
            face.Type(notice!=""?notice:_error,566,608,443,25,"#9c3736",9,"PlexBold");
    }

    private async void Export(WGWatchEntry[] records, Action refresh)
    {
        try
        {
            var file=await IoCManager.Resolve<IFileDialogManager>().SaveFile(new FileDialogFilters(new FileDialogFilters.Group("txt")),
                appendExtension: true);
            if (file==null)
                return;
            await using var writer=new StreamWriter(file.Value.fileStream,Encoding.UTF8);
            foreach(var e in records)
                await writer.WriteLineAsync($"{e.Time}   {e.Kind}   {e.Detail}   {e.Author}");
        }
        catch (Exception)
        {
            _error=L("save-error");
            refresh();
        }
    }
}
