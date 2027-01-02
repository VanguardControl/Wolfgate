using System.Numerics;
using Content.Client.Resources;
using Content.Client._WG.FontAwesome;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.AsfWatch;

/// <summary>Lettering and live controls laid on the original Lantern instrument artwork.</summary>
internal sealed class WGWatchSurface : LayoutContainer
{
    internal const string White = "#eeeef5", Lilac = "#cebbfa", Brass = "#ffca7e", Grey = "#b6b6c6";
    internal const string Jade = "#89e6c4", Ink = "#323449", Plum = "#685476", Dark = "#181924";
    internal static string L(string key) => Loc.GetString("wg-watch-" + key);
    internal static Color C(string hex) => Color.FromHex(hex);
    internal static Texture Art(string name) =>
        IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>("/Textures/_WG/AsfWatch/faces/" + name + ".png").Texture;
    internal static Font Face(string family, int size) =>
        IoCManager.Resolve<IResourceCache>().GetFont(new[]
        {
            "/Fonts/_WG/AsfWatch/" + family + ".ttf",
            "/Fonts/NotoSans/NotoSans-Regular.ttf",
        }, size);

    internal T Put<T>(T child, int x, int y, int w, int h) where T : Control
    {
        child.SetSize = child.MinSize = child.MaxSize = new Vector2(w, h);
        AddChild(child);
        SetPosition(child, new Vector2(x, y));
        return child;
    }

    internal Label Type(string text, int x, int y, int w, int h, string ink = White, int points = 10,
        string family = "Plex", Label.AlignMode align = Label.AlignMode.Left)
    {
        return Put(new Label
        {
            Text = text, FontOverride = Face(family, points), FontColorOverride = C(ink),
            Align = align, VAlign = Label.VAlignMode.Center, ClipText = true,
            MouseFilter = MouseFilterMode.Ignore,
        }, x, y, w, h);
    }

    internal void Glyph(string glyph, int x, int y, int w, int h, string ink, int points = 11)
    {
        var icon = WGFontAwesome.Label(glyph, points);
        icon.Align = Label.AlignMode.Center;
        icon.VAlign = Label.VAlignMode.Center;
        icon.FontColorOverride = C(ink);
        icon.MouseFilter = MouseFilterMode.Ignore;
        Put(icon, x, y, w, h);
    }

    internal void Fill(int x, int y, int w, int h, string color) =>
        Put(new WGWatchPlate { Tint = C(color) }, x, y, w, h);

    internal void Print(string name, int x, int y, int w, int h) =>
        Put(new WGWatchPlate { Image = Art(name) }, x, y, w, h);

    internal WGWatchKey Key(int x, int y, int w, int h, Action action, string? tip = null,
        string? fill = null, int cap = -1)
    {
        var button = Put(new WGWatchKey { Cap = cap, Fill = fill == null ? null : C(fill), ToolTip = tip }, x, y, w, h);
        button.OnPressed += _ => action();
        return button;
    }

    internal void Button(string title, int x, int y, int w, int h, Action action, string fill = "#38364b",
        string ink = White, int size = 10)
    {
        Key(x,y,w,h,action,title,fill);
        Type(title,x+3,y,w-6,h,ink,size,"PlexBold",Label.AlignMode.Center);
    }
}

/// <summary>Non-interactive printed material behind the controls.</summary>
internal sealed class WGWatchPlate : Control
{
    internal Texture? Image;
    internal Color Tint;
    public WGWatchPlate() => MouseFilter = MouseFilterMode.Ignore;
    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Image != null)
            handle.DrawTextureRect(Image, PixelSizeBox);
        else
            handle.DrawRect(PixelSizeBox, Tint);
    }
}

/// <summary>Physical key with separate up, lamp-on and amber caps.</summary>
internal sealed class WGWatchKey : BaseButton
{
    internal int Cap = -1;
    internal Color? Fill;
    protected override void Draw(DrawingHandleScreen handle)
    {
        if (Cap >= 0)
        {
            var top = Cap * 42;
            handle.DrawTextureRectRegion(WGWatchSurface.Art("keys"), PixelSizeBox, new UIBox2(0, top, 102, top + 42));
        }
        else if (Fill is { } color)
            handle.DrawRect(PixelSizeBox, color);
        if (DrawMode is DrawModeEnum.Pressed or DrawModeEnum.Hover)
            handle.DrawRect(PixelSizeBox, DrawMode == DrawModeEnum.Pressed ? new Color(0,0,0,65) : new Color(255,250,220,27));
    }
}
