// WOLFGATE(Species): ported from HardLight
// SPDX-FileCopyrightText: 2025 ATDoop <bug@bug.bug>
// SPDX-FileCopyrightText: 2025 corresp0nd <46357632+corresp0nd@users.noreply.github.com>
// SPDX-FileCopyrightText: 2025 taydeo <td12233a@gmail.com>
//
// SPDX-License-Identifier: AGPL-3.0-or-later AND MIT

using System.Linq; // WOLFGATE(RaceThaven)
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;

namespace Content.Server._Impstation.Thaven;

public sealed class ThavenMoodsEui : BaseEui
{
    private readonly ThavenMoodsSystem _thavenMoodsSystem;
    private readonly EntityManager _entityManager;
    private readonly IAdminManager _adminManager;

    private List<ThavenMood> _moods = new();
    private ISawmill _sawmill = default!;
    private EntityUid _target;

    public ThavenMoodsEui(ThavenMoodsSystem thavenMoodsSystem, EntityManager entityManager, IAdminManager manager)
    {
        _thavenMoodsSystem = thavenMoodsSystem;
        _entityManager = entityManager;
        _adminManager = manager;
        _sawmill = Logger.GetSawmill("thaven-moods-eui");
    }

    public override EuiStateBase GetNewState()
    {
        return new ThavenMoodsEuiState(_moods, _entityManager.GetNetEntity(_target));
    }

    public void UpdateMoods(ThavenMoodsBoundComponent? comp, EntityUid player)
    {
        if (!IsAllowed())
            return;

        var moods = _thavenMoodsSystem.GetActiveMoods(player, comp, false);
        _target = player;
        _moods = moods.ToList(); // WOLFGATE(RaceThaven): what the editor shows, whatever happens to the Thaven meanwhile
        StateDirty();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not ThavenMoodsSaveMessage message)
            return;

        if (!IsAllowed())
            return;

        // WOLFGATE(RaceThaven) START: only the Thaven the window was opened for, and each Mood keeps its source
        if (!_entityManager.TryGetComponent(_target, out ThavenMoodsBoundComponent? comp))
            return;

        _thavenMoodsSystem.SaveEdited(_target, message.Moods, _moods.Select(mood => mood.Id).ToList(), Player);
        UpdateMoods(comp, _target);
        // WOLFGATE END
    }

    private bool IsAllowed()
    {
        var adminData = _adminManager.GetAdminData(Player);
        if (adminData == null || !adminData.HasFlag(AdminFlags.Moderator))
        {
            _sawmill.Warning($"Player {Player.UserId} tried to open / use thaven moods UI without permission.");
            return false;
        }

        return true;
    }
}
