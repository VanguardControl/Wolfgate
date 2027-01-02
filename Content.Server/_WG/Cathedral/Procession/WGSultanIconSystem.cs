using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server.Popups;
using Content.Server._WG.BankLedger;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Hope;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Content.Shared.Verbs;
using Content.Shared._WG.BankLedger;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Procession;

/// <summary>The icon itself: how it is lit, put out and broken, and where one is to be had.</summary>
public sealed partial class WGSultanIconSystem : EntitySystem
{
    /// <summary>What lighting it on the evening when nobody speaks counts for with every squad.</summary>
    private const float Loud = 30f;

    private static readonly EntProtoId Icon = "WGSultanIcon";

    [Dependency] private BankSystem _bank = default!;
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _looks = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGReliquarySystem _reliquary = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGSultanIconComponent, InteractUsingEvent>(OnUsing);
        SubscribeLocalEvent<WGSultanIconComponent, GetVerbsEvent<ActivationVerb>>(OnVerbs);
        SubscribeLocalEvent<WGSultanIconComponent, WGLightIconDoAfterEvent>(OnLighted);
        SubscribeLocalEvent<WGSultanIconComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGSultanIconComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSultanIconLenderComponent, GetVerbsEvent<ActivationVerb>>(OnLenderVerbs);
        SubscribeLocalEvent<WGSultanIconLenderComponent, InteractUsingEvent>(OnReturned);
    }

    /// <summary>One lies in the Reliquary, from the last who tried.</summary>
    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        var cases = WGCathedralLandSystem.Posts(args.Ground.Comp, WGCathedralLandSystem.ChurchName, WGCathedralPostKind.Case).ToList();
        if (cases.Count > 0 && cases[cases.Count / 2].Entity is { } stood)
            _reliquary.PutAt(Transform(stood).Coordinates, SpawnAtPosition(Icon, Transform(stood).Coordinates));
    }

    private void OnUsing(Entity<WGSultanIconComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !IsHot(args.Used))
            return;

        args.Handled = true;
        TryLight(ent, args.User, args.Used);
    }

    private void OnVerbs(Entity<WGSultanIconComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Broken)
            return;

        var user = args.User;
        if (ent.Comp.Lit)
        {
            args.Verbs.Add(new ActivationVerb { Text = Loc.GetString("wg-cathedral-icon-put-out"), Act = () => SetLit(ent, false) });
            return;
        }

        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("wg-cathedral-icon-light"),
            Act = () =>
            {
                foreach (var held in _hands.EnumerateHeld(user))
                {
                    if (!IsHot(held))
                        continue;

                    TryLight(ent, user, held);
                    return;
                }

                _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-no-flame"), ent, user);
            },
        });
    }

    private void TryLight(Entity<WGSultanIconComponent> ent, EntityUid user, EntityUid flame)
    {
        if (ent.Comp.Broken)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-broken"), ent, user);
            return;
        }

        if (!ent.Comp.Lit)
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(ent.Comp.LightTime), new WGLightIconDoAfterEvent(), ent, ent, flame)
            {
                BreakOnMove = true,
                NeedHand = true,
            });
    }

    private void OnLighted(Entity<WGSultanIconComponent> ent, ref WGLightIconDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Broken)
            return;

        args.Handled = true;
        SetLit(ent, true);
    }

    private bool IsHot(EntityUid uid)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(uid, hot);
        return hot.IsHot;
    }

    /// <summary>Lights the lamp, and it sings; or puts it out.</summary>
    public void SetLit(Entity<WGSultanIconComponent> ent, bool lit)
    {
        if (ent.Comp.Lit == lit || lit && ent.Comp.Broken)
            return;

        ent.Comp.Lit = lit;
        Dirty(ent);
        if (TryComp<WGHymnSourceComponent>(ent, out var hymn))
        {
            hymn.Silent = !lit;
            Dirty(ent, hymn);
        }

        _lights.SetEnabled(ent, lit);
        _looks.SetData(ent, WGSultanIconVisuals.Lit, lit);
        _items.SetHeldPrefix(ent, lit ? "lit" : null);
        if (lit)
            Break(ent);
    }

    /// <summary>On the evening when nobody speaks this is heard by everybody, and that is the end of the feast.</summary>
    private void Break(EntityUid icon)
    {
        var xform = Transform(icon);
        if (_feasts.On?.Mute != true || !HasComp<WGCathedralLayerComponent>(xform.MapUid))
            return;

        _feasts.Keep(null);
        _garrison.Noise(_transform.GetWorldPosition(xform), Loud);
    }

    private void OnDamaged(Entity<WGSultanIconComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Broken || args.Damageable.TotalDamage.Float() < ent.Comp.Breaks)
            return;

        SetLit(ent, false);
        ent.Comp.Broken = true;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-breaks"), ent, PopupType.LargeCaution);
    }

    private void OnExamined(Entity<WGSultanIconComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Broken ? "wg-cathedral-icon-examine-broken" : ent.Comp.Lit ? "wg-cathedral-icon-examine-lit" : "wg-cathedral-icon-examine"));
    }

    private void OnLenderVerbs(Entity<WGSultanIconLenderComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        // Nobody has a use for one before the Shard is there to carry it down.
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Gave || !_world.TryGetWorld(out _))
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("wg-cathedral-icon-borrow"),
            Message = Loc.GetString("wg-cathedral-icon-borrow-desc", ("deposit", ent.Comp.Deposit)),
            Act = () => Lend(ent, user),
        });
    }

    private void Lend(Entity<WGSultanIconLenderComponent> ent, EntityUid user)
    {
        if (ent.Comp.Gave)
            return;

        bool paid;
        using (_bankLedger.Reason(WGBankLedgerKind.Payment, Loc.GetString("wg-bank-ledger-note-cathedral-icon")))
            paid = _bank.TryBankWithdraw(user, ent.Comp.Deposit);
        if (!paid)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-borrow-poor", ("deposit", ent.Comp.Deposit)), ent, user);
            return;
        }

        ent.Comp.Gave = true;
        ent.Comp.Lent = SpawnAtPosition(ent.Comp.Icon, Transform(user).Coordinates);
        _hands.TryPickupAnyHand(user, ent.Comp.Lent.Value);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-borrowed", ("deposit", ent.Comp.Deposit)), ent, user, PopupType.Medium);
    }

    private void OnReturned(Entity<WGSultanIconLenderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Lent != args.Used || !TryComp<WGSultanIconComponent>(args.Used, out var icon))
            return;

        args.Handled = true;
        if (icon.Broken)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-return-broken"), ent, args.User);
            return;
        }

        bool repaid;
        using (_bankLedger.Reason(WGBankLedgerKind.Refund, Loc.GetString("wg-bank-ledger-note-cathedral-icon")))
            repaid = _bank.TryBankDeposit(args.User, ent.Comp.Deposit, tax: false);
        if (!repaid)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-return-later"), ent, args.User);
            return;
        }

        ent.Comp.Lent = null;
        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-icon-returned", ("deposit", ent.Comp.Deposit)), ent, args.User, PopupType.Medium);
    }
}
