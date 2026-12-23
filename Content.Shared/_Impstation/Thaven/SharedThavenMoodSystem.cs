// WOLFGATE(Species): Thaven moods, ported from HardLight
// SPDX-FileCopyrightText: 2025 ATDoop <bug@bug.bug>
// SPDX-FileCopyrightText: 2025 corresp0nd <46357632+corresp0nd@users.noreply.github.com>
// SPDX-FileCopyrightText: 2025 taydeo <td12233a@gmail.com>
//
// SPDX-License-Identifier: AGPL-3.0-or-later AND MIT

using Content.Shared.Emag.Systems;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared.Mindshield.Components; // WOLFGATE(RaceThaven)
using Content.Shared.Popups; // WOLFGATE(RaceThaven)

namespace Content.Shared._Impstation.Thaven;

public abstract partial class SharedThavenMoodSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!; // WOLFGATE(RaceThaven)
    [Dependency] private SharedPopupSystem _popup = default!; // WOLFGATE(RaceThaven)

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ThavenMoodsBoundComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<ThavenMoodsBoundComponent, GotUnEmaggedEvent>(OnUnEmagged); // WOLFGATE(RaceThaven)
    }
    protected virtual void OnEmagged(EntityUid uid, ThavenMoodsBoundComponent comp, ref GotEmaggedEvent args)
    {
        // WOLFGATE(RaceThaven) START: a tool for locks does nothing, and one that would change nothing keeps its charge
        if (args.Handled || !_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        if (!comp.CanBeEmagged || HasComp<MindShieldComponent>(uid) || _emag.CheckFlag(uid, EmagType.Interaction))
        {
            _popup.PopupClient(Loc.GetString("wg-thaven-emag-refused"), uid, args.UserUid);
            return;
        }
        // WOLFGATE END

        args.Handled = true;
    }

    // WOLFGATE(RaceThaven) START: the tool that undoes an emag works on them too
    protected virtual void OnUnEmagged(EntityUid uid, ThavenMoodsBoundComponent comp, ref GotUnEmaggedEvent args)
    {
        if (!args.Handled && _emag.CompareFlag(args.Type, EmagType.Interaction) && _emag.CheckFlag(uid, EmagType.Interaction))
            args.Handled = true;
    }
    // WOLFGATE END
}
