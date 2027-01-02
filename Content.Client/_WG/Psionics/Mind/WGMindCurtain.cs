using Content.Client._WG.MeleeCombat;
using Content.Client._WG.Planets;
using Content.Client._WG.Vehicles.Ui;
using Content.Client._WG.Warmth;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>Fades the ordinary interface out while an Esper's eyes are shut, and gives it back as it was. The chat stays: ears are still open.</summary>
public sealed class WGMindCurtain
{
    private readonly List<(Control Control, Color Was, bool Shown)> _faded = new();

    /// <summary>Gathers up the interface over the view, except one control of its own.</summary>
    public void Gather(Control control, Control? except)
    {
        foreach (var child in control.Children)
        {
            if (child is MainViewport or ChatBox || child == except)
                continue;

            if (child is UIWidget)
                _faded.Add((child, child.Modulate, child.Visible));
            else if (!Holds<ChatBox>(child) || Holds<MainViewport>(child))
                Gather(child, except);
        }
    }

    /// <summary>Gathers up the gauges other modules hang over the screen. Announcements stay, as the chat does.</summary>
    public void GatherGauges(Control popups)
    {
        foreach (var child in popups.Children)
        {
            if (child is WGWarmthHud or WGPlanetTimepieceHud or WGMeleeModeHud or WGVehicleDashboard)
                _faded.Add((child, child.Modulate, child.Visible));
        }
    }

    /// <summary>How much of it shows, from 0 to 1.</summary>
    public void Set(float shown)
    {
        foreach (var (control, was, visible) in _faded)
        {
            // Pictures of items don't take a tint, so they go when the lids are nearly shut.
            control.Modulate = was.WithAlpha(was.A * shown);
            control.Visible = visible && shown > 0.25f;
        }
    }

    public void Restore()
    {
        foreach (var (control, was, visible) in _faded)
        {
            control.Modulate = was;
            control.Visible = visible;
        }

        _faded.Clear();
    }

    private static bool Holds<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T || Holds<T>(child))
                return true;
        }

        return false;
    }
}
