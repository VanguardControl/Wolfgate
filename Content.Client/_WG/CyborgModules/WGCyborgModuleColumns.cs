using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CyborgModules;

/// <summary>
/// Places the shop, the start modules and the bill. With room for it, the last two get a column of their own first and the
/// shop the rest, and each list scrolls by itself, so the bill stays in view. Else they go over the shop and the page
/// scrolls as a whole.
/// </summary>
public sealed class WGCyborgModuleColumns : Container
{
    /// <summary>The width from which the shop has room beside the column.</summary>
    private const float WideWidth = 700;

    /// <summary>The width from which the start modules and the bill have room beside each other over the shop.</summary>
    private const float PairWidth = 520;

    private const float SideWidth = 310;
    private const float Gap = 10;

    private readonly Control _shop;
    private readonly Control _list;
    private readonly Control _bill;
    private readonly ScrollContainer _shopScroll;
    private readonly ScrollContainer _listScroll;
    private bool _wide;
    private bool _pair;

    public WGCyborgModuleColumns(Control shop, ScrollContainer shopScroll, Control list, ScrollContainer listScroll, Control bill)
    {
        _shop = shop;
        _shopScroll = shopScroll;
        _list = list;
        _listScroll = listScroll;
        _bill = bill;
        AddChild(shop);
        AddChild(list);
        AddChild(bill);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = availableSize.X;
        _wide = width >= WideWidth;
        _pair = !_wide && width >= PairWidth;
        SetScrolls(_shopScroll, _wide, 160);
        SetScrolls(_listScroll, _wide, 60);

        var side = _wide ? SideWidth : _pair ? (width - Gap) / 2 : width;
        _list.Measure(new Vector2(side, availableSize.Y));
        _bill.Measure(new Vector2(side, availableSize.Y));
        _shop.Measure(new Vector2(_wide ? width - side - Gap : width, availableSize.Y));

        var column = _list.DesiredSize.Y + Gap + _bill.DesiredSize.Y;
        if (_wide)
            return new Vector2(side + Gap + _shop.DesiredSize.X, Math.Max(column, _shop.DesiredSize.Y));

        var top = _pair ? Math.Max(_list.DesiredSize.Y, _bill.DesiredSize.Y) : column;
        return new Vector2(width, top + Gap + _shop.DesiredSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var (width, height) = finalSize;
        var bill = _bill.DesiredSize.Y;
        if (_wide)
        {
            var left = width - SideWidth;
            var billTop = Math.Max(height - bill, 0);
            _shop.Arrange(new UIBox2(0, 0, left - Gap, height));
            _list.Arrange(new UIBox2(left, 0, width, Math.Max(billTop - Gap, 0)));
            _bill.Arrange(new UIBox2(left, billTop, width, Math.Max(height, billTop)));
            return finalSize;
        }

        var list = _list.DesiredSize.Y;
        float top;
        if (_pair)
        {
            var half = (width - Gap) / 2;
            top = Math.Max(list, bill);
            _list.Arrange(new UIBox2(0, 0, half, top));
            _bill.Arrange(new UIBox2(half + Gap, 0, width, top));
        }
        else
        {
            top = list + Gap + bill;
            _list.Arrange(new UIBox2(0, 0, width, list));
            _bill.Arrange(new UIBox2(0, list + Gap, width, top));
        }

        _shop.Arrange(new UIBox2(0, top + Gap, width, Math.Max(height, top + Gap)));
        return finalSize;
    }

    /// <summary>Lets a list scroll by itself, or takes all the height it needs.</summary>
    private void SetScrolls(ScrollContainer scroll, bool scrolls, float minHeight)
    {
        var min = scrolls ? minHeight : 0;
        if (scroll.VScrollEnabled == scrolls && scroll.MinHeight == min)
            return;

        scroll.ReturnMeasure = !scrolls;
        scroll.VScrollEnabled = scrolls;
        scroll.MinHeight = min;

        // A panel offered the same width as in the other layout would keep its old height, so all of them measure again.
        for (Control? control = scroll; control != null && control != this; control = control.Parent)
        {
            control.InvalidateMeasure();
        }
    }
}
