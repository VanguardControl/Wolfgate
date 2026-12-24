using Content.Server._Common.Consent;
using Content.Server._NF.CryoSleep;
using Content.Shared._Common.Consent;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>
/// Keeps what is a player's own out of the hands of someone who plays their character. Most of the game reads the account of whoever
/// is attached to a body, so a borrower would pay their own bank and fill their own boxes with the owner's things. The account goes off the
/// body, consoles and papers that act for a person stay shut, nothing is saved, and the body consents to what both players do.
/// </summary>
public sealed partial class WGBorrowedBodySystem : EntitySystem
{
    [Dependency] private ConsentSystem _consent = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IServerConsentManager _consents = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBorrowedBodyComponent, UserOpenActivatableUIAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGBorrowedBodyComponent, ContainerGettingInsertedAttemptEvent>(OnInsertAttempt);
    }

    /// <summary>Whether a body is this player's character, though someone else plays it.</summary>
    public bool BelongsTo(EntityUid body, NetUserId user)
    {
        return TryComp<WGBorrowedBodyComponent>(body, out var borrowed) && borrowed.OwnerUser == user.ToString();
    }

    /// <summary>Marks a body as played by someone else than its owner. The first owner stays the owner.</summary>
    public void Lend(EntityUid body, NetUserId owner)
    {
        _ui.CloseUserUis(body);
        if (HasComp<WGBorrowedBodyComponent>(body))
            return;

        var borrowed = EnsureComp<WGBorrowedBodyComponent>(body);
        borrowed.OwnerUser = owner.ToString();
        borrowed.HadBank = RemComp<BankAccountComponent>(body);
    }

    /// <summary>The body is its owner's again. Call it once they are attached: the account reads its balance from them.</summary>
    public void GiveBack(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<WGBorrowedBodyComponent>(body, out var borrowed))
            return;

        _ui.CloseUserUis(body);
        var hadBank = borrowed.HadBank;
        RemComp<WGBorrowedBodyComponent>(body);
        if (hadBank)
            EnsureComp<BankAccountComponent>(body);
    }

    /// <summary>Works out again what the body consents to, after another player has come to it.</summary>
    public void RefreshConsent(EntityUid body)
    {
        if (_mind.TryGetMind(body, out _, out var mind) && mind.UserId is { } user)
            _consent.WgRefresh(body, _consents.GetPlayerConsentSettings(user));
    }

    /// <summary>
    /// What a body consents to: for a borrowed one, what its owner and everyone who plays it all do. A player who has left consents to
    /// nothing. Any other body has the settings it was given.
    /// </summary>
    public PlayerConsentSettings Strictest(EntityUid body, PlayerConsentSettings settings)
    {
        if (!TryComp<WGBorrowedBodyComponent>(body, out var borrowed))
            return settings;

        var users = new HashSet<NetUserId>();
        if (Guid.TryParse(borrowed.OwnerUser, out var owner))
            users.Add(new NetUserId(owner));
        if (_mind.TryGetMind(body, out _, out var mind) && mind.UserId is { } minded)
            users.Add(minded);
        if (TryComp<ActorComponent>(body, out var actor))
            users.Add(actor.PlayerSession.UserId);

        var strict = new PlayerConsentSettings { Freetext = settings.Freetext };
        foreach (var toggle in _prototypes.EnumeratePrototypes<ConsentTogglePrototype>())
        {
            // Every toggle allows something, so one no is a no.
            var on = true;
            foreach (var user in users)
            {
                on &= _consents.GetPlayerConsentSettings(user).Toggles.GetValueOrDefault(new ProtoId<ConsentTogglePrototype>(toggle.ID), toggle.DefaultState) == "on";
            }

            strict.Toggles[toggle.ID] = on ? "on" : "off";
        }

        return strict;
    }

    private void OnOpenAttempt(Entity<WGBorrowedBodyComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (args.Cancelled || !TryComp<WGCouncilComponent>(ent, out var council) || council.Personal == null
            || _whitelist.IsWhitelistFail(council.Personal, args.Target))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-console"), ent, ent);
    }

    /// <summary>Cryosleep takes a character out of the round, which is for its own player to decide.</summary>
    private void OnInsertAttempt(Entity<WGBorrowedBodyComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!HasComp<CryoSleepComponent>(args.Container.Owner))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-diona-borrowed-refuse-cryo"), ent, ent);
    }
}
