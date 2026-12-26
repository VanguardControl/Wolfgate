using System.IO;
using Content.Server.EUI;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;
using Robust.Server.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Server._WG.PlayerPanel;

/// <summary>
/// Server half of one admin's Player Panel: whom it is open on, which sections are shown and what was sent of them.
/// Everything goes in messages, which arrive in order, and only when it changed.
/// </summary>
public sealed partial class WGPlayerPanelEui : BaseEui
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IRobustSerializer _serializer = default!;

    private readonly WGPlayerPanelSystem _panels;
    private readonly Dictionary<string, Shown> _shown = new();

    private string _tab = WGPlayerPanelIds.Overview;
    private byte[] _sentView = Array.Empty<byte>();
    private EntityUid? _picture;
    private bool _closed;

    /// <summary>The player the panel is open on; null until the first one is picked.</summary>
    public NetUserId? User { get; private set; }

    /// <summary>The slot of the saved character that is open; null while the panel is on the round.</summary>
    public int? Slot { get; private set; }

    /// <summary>The line the last action left, for tests.</summary>
    public WGPlayerPanelResult? LastResult { get; private set; }

    public WGPlayerPanelEui(WGPlayerPanelSystem panels)
    {
        IoCManager.InjectDependencies(this);
        _panels = panels;
    }

    public override void Opened()
    {
        base.Opened();
        _panels.PanelOpened(this);
    }

    public override void Closed()
    {
        base.Closed();
        _closed = true;
        SetPicture(null);
        _panels.PanelClosed(this);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (_closed)
            return;

        if (!_panels.Flags(Player).HasFlag(WGPlayerPanelIds.Base))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case WGPlayerPanelSelectMessage select:
                Select(select.User, select.Slot);
                break;
            case WGPlayerPanelTabMessage tab:
                _tab = tab.Tab ?? string.Empty;
                Reload();
                break;
            case WGPlayerPanelActionMessage action:
                Run(action);
                break;
        }
    }

    /// <summary>
    /// Opens a player, or one of their saved characters, on a tab if one is named. A player nobody has seen is refused.
    /// </summary>
    public void Select(NetUserId user, int? slot = null, string? tab = null)
    {
        if (_panels.Subject(user, slot) == null)
        {
            SendResult(WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-nobody")));
            return;
        }

        User = user;
        Slot = slot;
        if (tab != null)
        {
            // Told before the view is sent, so the window doesn't ask for the tab again.
            _tab = tab;
            SendMessage(new WGPlayerPanelShowTabMessage(tab));
        }

        Reload();
    }

    /// <summary>Brings the window to the front, on the tab that is open.</summary>
    public void BringForward()
    {
        SendMessage(new WGPlayerPanelShowTabMessage(string.Empty));
    }

    /// <summary>Sends everything shown again, database parts included.</summary>
    public void Reload()
    {
        _shown.Clear();
        _sentView = Array.Empty<byte>();
        Refresh();
    }

    /// <summary>Loads one section again, if it is shown.</summary>
    public void ReloadSection(string id)
    {
        if (_shown.Remove(id))
            Refresh();
    }

    /// <summary>Sends what changed since the last time, and loads the sections that have come into view.</summary>
    public void Refresh()
    {
        if (_closed || User is not { } user || _panels.Request(Player, user, Slot) is not { } request)
            return;

        var view = _panels.BuildView(request);
        SetPicture(request.Subject.Body);
        var packed = Pack(view);
        if (!packed.AsSpan().SequenceEqual(_sentView))
        {
            _sentView = packed;
            SendMessage(new WGPlayerPanelViewMessage(view));
        }

        foreach (var info in view.Sections)
        {
            if (info.Tab != WGPlayerPanelIds.Header && info.Tab != _tab || info.Blocked != null)
            {
                // Forgotten, so it is loaded again when it comes back into view.
                _shown.Remove(info.Id);
                continue;
            }

            if (_panels.Section(info.Id) is not { } section)
                continue;

            if (!_shown.TryGetValue(info.Id, out var shown))
                Load(section, request);
            else if (shown.Loaded && section.Refreshes)
                Send(section, shown, request);
        }
    }

    public void SendRoster(WGPlayerPanelRosterMessage message)
    {
        if (!_closed)
            SendMessage(message);
    }

    /// <summary>Runs the slow part of a section, then sends it, unless the panel has moved on meanwhile.</summary>
    private async void Load(WGPlayerPanelSection section, WGPlayerPanelRequest request)
    {
        var shown = new Shown();
        _shown[section.Id] = shown;
        try
        {
            shown.Data = await section.Load(request);
            if (_closed || _shown.GetValueOrDefault(section.Id) != shown || User is not { } user)
                return;

            // Read again: the viewer's flags and the player's body can both have changed while the database answered.
            if (_panels.Request(Player, user, Slot) is not { } now || _panels.Refusal(section, now) != null)
            {
                _shown.Remove(section.Id);
                return;
            }

            if (now.Flags != request.Flags)
            {
                // Loaded for flags the viewer doesn't hold any more.
                _shown.Remove(section.Id);
                Load(section, now);
                return;
            }

            shown.Loaded = true;
            Send(section, shown, now);
        }
        catch (Exception e)
        {
            Failed(section.Id, e);
        }
    }

    private void Send(WGPlayerPanelSection section, Shown shown, WGPlayerPanelRequest request)
    {
        WGPlayerPanelData? data;
        try
        {
            data = section.GetData(request, shown.Data);
        }
        catch (Exception e)
        {
            // One broken section must not stop the others, or the panels of other staff.
            Failed(section.Id, e);
            return;
        }

        var packed = Pack(data);
        if (shown.Sent is { } sent && packed.AsSpan().SequenceEqual(sent))
            return;

        shown.Sent = packed;
        SendMessage(new WGPlayerPanelSectionMessage(request.Subject.User, request.Subject.Slot, section.Id, data));
    }

    private async void Run(WGPlayerPanelActionMessage msg)
    {
        // A press meant for the player who was open before must not land on this one.
        if (msg.User != User || msg.Slot != Slot)
        {
            SendResult(WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-moved-on")));
            return;
        }

        try
        {
            var result = await _panels.Run(Player, msg.User, msg.Slot, msg.Section ?? string.Empty, msg.Action ?? string.Empty, msg.Args, msg.Confirmed);
            SendResult(result);
            if (result.Data is { } data && !_closed && msg.User == User && msg.Slot == Slot)
                SendMessage(new WGPlayerPanelSectionMessage(msg.User, msg.Slot, msg.Section ?? string.Empty, data));

            Refresh();
        }
        catch (Exception e)
        {
            Failed($"{msg.Section}/{msg.Action}", e);
        }
    }

    private void Failed(string what, Exception e)
    {
        _log.GetSawmill("wg.player_panel").Error($"{what} failed for {Player.Name}: {e}");
        SendResult(WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-error", ("what", what))));
    }

    private void SendResult(WGPlayerPanelResult result)
    {
        LastResult = result;
        if (!_closed)
            SendMessage(new WGPlayerPanelResultMessage(result.Done, result.Text));
    }

    /// <summary>
    /// Sends the viewer the player's body wherever it is, so the header can draw it as it looks. That is the one body
    /// with what it wears and carries, for as long as the panel shows it.
    /// </summary>
    private void SetPicture(EntityUid? body)
    {
        if (_picture == body)
            return;

        var overrides = _entMan.System<PvsOverrideSystem>();
        if (_picture is { } old && _entMan.EntityExists(old))
            overrides.RemoveSessionOverride(old, Player);

        _picture = body;
        if (body is { } shown)
            overrides.AddSessionOverride(shown, Player);
    }

    private byte[] Pack(object? data)
    {
        if (data == null)
            return Array.Empty<byte>();

        using var stream = new MemoryStream();
        _serializer.Serialize(stream, data);
        return stream.ToArray();
    }

    /// <summary>A section in view: what its slow part returned, and what was last sent of it.</summary>
    private sealed class Shown
    {
        public bool Loaded;
        public object? Data;
        public byte[]? Sent;
    }
}
