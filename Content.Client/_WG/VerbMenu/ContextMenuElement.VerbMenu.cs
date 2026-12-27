using Robust.Client.UserInterface;

namespace Content.Client.ContextMenu.UI;

public partial class ContextMenuElement
{
    /// <summary>
    /// Makes the row as wide as its menu with the text on the left, or for the classic menu only as wide as the widest row.
    /// </summary>
    public void WgSetLayout(bool classic)
    {
        HorizontalExpand = !classic;
        Label.HorizontalAlignment = classic ? HAlignment.Stretch : HAlignment.Left;
    }
}
