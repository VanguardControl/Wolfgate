using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.SideServer;
using Content.Shared.Popups;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>Waits for the payments and chemical transfers of a player's characters that are being saved.</summary>
    Task WaitForTransfers(NetUserId user);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task WaitForTransfers(NetUserId user)
    {
        await WaitForViperPayment(user);
        await WaitForChemicalWrites(user, CancellationToken.None);
    }

    /// <summary>
    /// What a client may not decide about a character it saves: which purse its balance is of, and on a side server its
    /// name, as standing with the contractors is kept under the name.
    /// </summary>
    private HumanoidCharacterProfile WGSideEdit(HumanoidCharacterProfile sent, HumanoidCharacterProfile? stored)
    {
        if (stored != null)
        {
            var kept = sent.WithPurse(stored.Purse, stored.BankBalance);
            return _wgSide.IsSide ? kept.WithName(stored.Name) : kept;
        }

        return sent.WithPurse(_wgSide.Purse, _wgSide.Purse switch
        {
            WGPurse.Bank => sent.BankBalance,
            WGPurse.Wallet => _wgSide.WalletStart,
            _ => WGPurseRules.Plenty,
        });
    }

    private bool WGHasOldMoney(PlayerPreferences? prefs)
    {
        return _wgSide.IsSide && prefs != null
               && prefs.Characters.Values.Any(c => c is HumanoidCharacterProfile profile && profile.Purse != _wgSide.Purse);
    }

    private void WGTellSide(NetUserId user, LocId message)
    {
        if (_playerManager.TryGetSessionById(user, out var session))
            _entityManager.System<SharedPopupSystem>().PopupCursor(Loc.GetString(message), session, PopupType.MediumCaution);
    }
}
