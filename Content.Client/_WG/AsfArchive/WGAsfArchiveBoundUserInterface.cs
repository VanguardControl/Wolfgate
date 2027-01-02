using Content.Shared._WG.AsfArchive;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._WG.AsfArchive;

/// <summary>Opens the ASF archive at whatever object carries it.</summary>
[UsedImplicitly]
public sealed class WGAsfArchiveBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGAsfArchiveWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGAsfArchiveWindow>();
        _window.Browsed += (page, query) => SendMessage(new WGArchiveBrowseMessage(page, query));
        _window.Filed += (title, text) => SendMessage(new WGArchiveFileMessage(title, text));
        _window.Judged += (id, accept) => SendMessage(new WGArchiveJudgeMessage(id, accept));
        _window.LorePressed += () => SendMessage(new WGArchiveLoreMessage());
        SendMessage(new WGArchiveBrowseMessage(0, ""));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WGArchivePageMessage page)
            _window?.Show(page);
    }
}
