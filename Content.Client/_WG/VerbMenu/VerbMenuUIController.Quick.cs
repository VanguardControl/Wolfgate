using System.Linq;
using Content.Client._WG.VerbMenu;
using Content.Client.ContextMenu.UI;
using Content.Shared._WG.VerbMenu;
using Content.Shared.Input;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client.Verbs.UI;

// The quick row: four actions for each kind of target, which a player can change.
public sealed partial class VerbMenuUIController
{
    /// <summary>The quick button whose action is being picked, or null.</summary>
    private int? _wgEditing;

    /// <summary>The keys of the quick row that have a row in the compact menu.</summary>
    private readonly HashSet<string> _wgCompactRows = new();

    /// <summary>The keys of the quick row for the open menu, left to right: the player's own, or else the ones it came with.</summary>
    private List<string> WgQuickKeys()
    {
        var keys = new List<string>();
        if (WGVerbQuickRows.Read(_wgConfig.GetCVar(WGVerbMenuCVars.QuickRows)).TryGetValue(_wgTarget.ID, out var own))
            keys.AddRange(own.Take(WGVerbMenuTop.QuickCount));

        for (var i = keys.Count; i < WGVerbMenuTop.QuickCount && i < _wgTarget.Quick.Count; i++)
        {
            keys.Add($"e:{_wgTarget.Quick[i].Id}");
        }

        return keys;
    }

    /// <summary>
    /// Gives each quick button its verb, if exactly one on offer fits. The buttons keep their places either way. Returns the
    /// verbs that lost their button because a late one fits it as well, which have to be listed instead.
    /// </summary>
    private List<Verb> WgBindQuick()
    {
        var dropped = new List<Verb>();
        if (_wgCompact || _wgTop is not { Disposed: false } top)
            return dropped;

        var keys = WgQuickKeys();
        for (var i = 0; i < top.Quick.Length; i++)
        {
            var button = top.Quick[i];
            button.Visible = i < keys.Count;
            if (i >= keys.Count)
                continue;

            // It never goes from one verb to another: the server's verbs must not change what a press does. When they make
            // it unclear which one is meant, it is greyed.
            var verb = _wgVerbs.Find(keys[i], CurrentVerbs, out var several);
            if (button.Verb is { } bound)
            {
                if (!several)
                {
                    _wgAbove.Add(bound);
                    continue;
                }

                dropped.Add(bound);
            }

            var (name, icon) = _wgVerbs.Describe(keys[i]);
            if (verb == null)
            {
                var reason = several ? "wg-verb-menu-quick-several" : "wg-verb-menu-quick-unavailable";
                var saved = icon == null && WGVerbMenuSystem.PictureOf(keys[i]) is { } specifier
                    ? EntityManager.System<SpriteSystem>().Frame0(specifier)
                    : null;
                button.Display(name, icon, saved, null, Loc.GetString(reason, ("action", name)));
                continue;
            }

            _wgAbove.Add(verb);
            var entry = _wgVerbs.EntryOf(verb);
            var shown = _wgVerbs.NameOf(verb, entry);
            var picture = verb.Icon != null ? EntityManager.System<SpriteSystem>().Frame0(verb.Icon) : null;
            icon = entry?.Icon ?? (picture == null ? icon : null);
            button.Display(shown, icon, picture, verb, verb.Message ?? shown);
            button.ReadyAt = _context.WgNewRowsReadyAt;
        }

        top.SetEditing(_wgEditing);
        dropped.RemoveAll(verb => top.Quick.Any(button => button.Verb == verb) || _wgStaffRows.Values.Any(row => row.Verb == verb));
        foreach (var verb in dropped)
        {
            _wgAbove.Remove(verb);
        }

        return dropped;
    }

    /// <summary>
    /// The compact menu has no quick row: what is on offer of it stands at the top of the list, in the order of the buttons.
    /// </summary>
    private void WgAddCompactQuick(ContextMenuPopup popup)
    {
        var index = 0;
        foreach (var key in WgQuickKeys().Distinct())
        {
            if (!_wgCompactRows.Contains(key))
            {
                if (_wgVerbs.Find(key, CurrentVerbs, out _) is not { } verb || !_wgAbove.Add(verb))
                    continue;

                _context.WgAddElement(popup, popup.MenuBody, WgMakeVerbRow(verb), index);
                _wgCompactRows.Add(key);
            }

            index++;
        }
    }

    private void WgOnQuickKey(WGVerbQuickButton button, GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIRightClick || args.Function == EngineKeyFunctions.UseSecondary)
        {
            args.Handle();
            WgEdit(_wgEditing == button.Slot ? null : button.Slot);
            return;
        }

        if (args.Function != EngineKeyFunctions.Use && args.Function != ContentKeyFunctions.ActivateItemInWorld)
            return;

        args.Handle();
        if (_wgEditing != null)
        {
            WgEdit(button.Slot);
            return;
        }

        if (button.Verb is not { } verb || button.ReadyAt > _wgTiming.RealTime)
            return;

        if (!button.Asking && !verb.Disabled && _wgVerbs.Asks(verb))
        {
            button.Ask(Loc.GetString("wg-verb-menu-confirm"));
            return;
        }

        ExecuteVerb(verb);
    }

    /// <summary>Starts picking an action for a quick button, or with null stops.</summary>
    private void WgEdit(int? slot)
    {
        _wgEditing = slot;
        _wgTop?.SetEditing(slot);
    }

    /// <summary>
    /// Takes a press on a row before its verb is looked at: while a quick button is being changed the row's action goes to
    /// that button, and a row that has only just appeared ignores it.
    /// </summary>
    private bool WgTakesPress(ContextMenuElement element, GUIBoundKeyEventArgs args)
    {
        if (element.WgReadyAt > _wgTiming.RealTime)
        {
            args.Handle();
            return true;
        }

        if (_wgEditing is not { } slot)
            return false;

        args.Handle();
        var verb = (element as VerbMenuElement)?.Verb ?? (element as ConfirmationMenuElement)?.Verb;
        if (verb != null)
            WgSetQuick(slot, _wgVerbs.KeyOf(verb));
        else if (element.HasSubMenu)
            _context.OpenSubMenu(element);

        return true;
    }

    /// <summary>Puts an action on a quick button. If another button has it, the two swap.</summary>
    private void WgSetQuick(int slot, string key)
    {
        var keys = WgQuickKeys();
        if (slot >= keys.Count)
            return;

        var other = keys.IndexOf(key);
        if (other >= 0)
            keys[other] = keys[slot];

        keys[slot] = key;
        _wgEditing = null;
        WgSaveQuick(keys);
    }

    private void WgMoveQuick(int by)
    {
        var keys = WgQuickKeys();
        if (_wgEditing is not { } slot || slot + by < 0 || slot + by >= keys.Count || slot >= keys.Count)
            return;

        (keys[slot], keys[slot + by]) = (keys[slot + by], keys[slot]);
        _wgEditing = slot + by;
        WgSaveQuick(keys);
    }

    private void WgResetQuick()
    {
        _wgEditing = null;
        WgSaveQuick(null);
    }

    /// <summary>Saves the quick row for this kind of target, or with null forgets the player's own.</summary>
    private void WgSaveQuick(List<string>? keys)
    {
        var rows = WGVerbQuickRows.Read(_wgConfig.GetCVar(WGVerbMenuCVars.QuickRows));
        if (keys == null)
            rows.Remove(_wgTarget.ID);
        else
            rows[_wgTarget.ID] = keys;

        _wgConfig.SetCVar(WGVerbMenuCVars.QuickRows, WGVerbQuickRows.Write(rows));
        _wgConfig.SaveToFile();
        WgRefill();
    }

    /// <summary>Fills the open menu again after the player changed the quick row.</summary>
    private void WgRefill()
    {
        if (OpenMenu is not { Disposed: false } menu)
            return;

        _context.CloseSubMenus(menu);
        _wgSelected = null;
        _wgTop?.Search.SetText(string.Empty, true);
        _wgTop?.SetEditing(_wgEditing);
        _wgTop?.ForgetVerbs();
        _context.WgClear(menu.MenuBody);
        FillVerbPopup(menu, keepRoom: false);
    }
}
