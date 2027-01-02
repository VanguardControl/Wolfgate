using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Logs;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Academy;

/// <summary>A printed certificate. It goes on saying what it said the day it was printed; only the register knows better.</summary>
[RegisterComponent, Access(typeof(WGEsperCertificateSystem))]
public sealed partial class WGEsperCertificateComponent : Component
{
    /// <summary>The saved character it was printed for.</summary>
    [DataField]
    public int ProfileId;

    [DataField]
    public WGEsperCertificateState Page = new();

    /// <summary>The Handler who has a pen to it now.</summary>
    public EntityUid? Writer;

    /// <summary>The sound of somebody writing in it.</summary>
    [DataField]
    public SoundSpecifier WriteSound = new SoundCollectionSpecifier("PaperScribbles", AudioParams.Default.WithVariation(0.1f));
}

/// <summary>
/// The card an Esper carries. Whoever holds a certificate has one in their pocket every shift, whatever their job, and the
/// lab's desk prints another. A card that no longer stands looks like any other until it is laid on that desk. It leaves
/// a space for a Handler to write in by hand.
/// </summary>
public sealed partial class WGEsperCertificateSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGEsperRegisterSystem _register = default!;
    [Dependency] private WGJobCardSystem _jobs = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicPersistenceSystem _persistence = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly EntProtoId Card = "WGEsperCertificate";
    private static readonly ProtoId<TagPrototype> Pen = "Write";
    private static readonly string[] Pockets = { "pocket1", "pocket2" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEsperArrivedEvent>(OnArrived);
        SubscribeLocalEvent<WGEsperCertificateComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGEsperCertificateComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGEsperCertificateComponent, InteractUsingEvent>(OnPen);
        Subs.BuiEvents<WGEsperCertificateComponent>(WGEsperCertificateUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
            subs.Event<WGEsperCertificateEntryMessage>(OnEntry);
        });
    }

    /// <summary>
    /// Everyone who holds a certificate comes aboard with it. Somebody it was taken from is told, and only them. It waits for
    /// a character who has been made a machine since.
    /// </summary>
    private void OnArrived(ref WGEsperArrivedEvent args)
    {
        if (_bodies.IsMachine(args.Mob))
            return;

        if (args.File.Certificate != WGEsperCertificate.None)
            Give(args.Mob, Print(args.File, Transform(args.Mob).Coordinates));
        else if (args.File.Withdrawn is { } withdrawn)
            _chat.Private(args.Mob, Loc.GetString("wg-esper-certificate-lost", ("day", WGEsperCertificates.Day(withdrawn.At))));
    }

    /// <summary>Prints a card with what is on somebody's file today, and the face the lab knows them by.</summary>
    public Entity<WGEsperCertificateComponent> Print(WGEsperFile file, EntityCoordinates at)
    {
        var uid = SpawnAtPosition(Card, at);
        var card = EnsureComp<WGEsperCertificateComponent>(uid);
        card.ProfileId = file.Id;
        card.Page = new WGEsperCertificateState
        {
            Name = file.Name,
            Species = file.Species,
            Number = file.Number,
            Certificate = file.Certificate,
            Seen = file.SeenDays(),
            Signer = file.Astral ? string.Empty : file.Signer,
            Signed = WGEsperCertificates.Day(file.Astral ? file.Seen[WGEsperProof.Pin] : file.SignedAt),
            Entry = file.Entry,
            EntryBy = file.EntryBy,
            Portrait = _persistence.Portrait(file.Id),
        };
        _meta.SetEntityName(uid, Loc.GetString("wg-esper-certificate-item", ("name", file.Name)));
        return (uid, card);
    }

    /// <summary>Puts a card where somebody will find it: a pocket, their bag, a hand, or the floor at their feet.</summary>
    private void Give(EntityUid mob, EntityUid card)
    {
        if (Pockets.Any(p => _inventory.TryEquip(mob, card, p, silent: true))
            || _inventory.TryGetSlotEntity(mob, "back", out var bag) && _storage.Insert(bag.Value, card, out _, playSound: false))
            return;

        _hands.TryPickupAnyHand(mob, card);
    }

    /// <summary>
    /// The lab's desk looks a card up. One that was taken back, or that names a certificate its bearer doesn't hold, has
    /// its seal cut out for good. Returns whether it still stands.
    /// </summary>
    public bool Check(Entity<WGEsperCertificateComponent> ent)
    {
        var page = ent.Comp.Page;
        if (page.Withdrawn != string.Empty)
            return false;

        var file = _register.Find(ent.Comp.ProfileId);
        if (file != null && file.Certificate >= page.Certificate && page.Certificate != WGEsperCertificate.None)
            return true;

        page.Withdrawn = file?.Withdrawn is { } withdrawn
            ? Loc.GetString("wg-esper-certificate-withdrawn-by", ("day", WGEsperCertificates.Day(withdrawn.At)), ("handler", withdrawn.By), ("envoy", withdrawn.With))
            : Loc.GetString("wg-esper-certificate-withdrawn-unknown");
        ent.Comp.Writer = null;
        Show(ent);
        return false;
    }

    #region The Handler's entry

    /// <summary>
    /// Whether somebody may write in a card, and tells them why not. That the register no longer agrees with it isn't a
    /// reason: only the desk knows.
    /// </summary>
    private bool MayWrite(Entity<WGEsperCertificateComponent> ent, EntityUid user)
    {
        var attempt = new PaperWriteAttemptEvent(ent.Owner);
        RaiseLocalEvent(user, ref attempt);
        string? why = null;
        if (ent.Comp.Page.Withdrawn != string.Empty)
            why = "wg-esper-certificate-no-seal";
        else if (!_jobs.HasCard(user, WGEsperRegisterSystem.Handler))
            why = "wg-esper-certificate-no-handler";
        else if (_register.Character(user) == ent.Comp.ProfileId)
            why = "wg-esper-certificate-no-own";
        else if (_side.IsSide)
            why = "wg-side-only-main";
        else if (!attempt.Cancelled)
            return true;

        if ((why ?? attempt.FailReason) is { } reason)
            _popup.PopupCursor(Loc.GetString(reason), user, PopupType.SmallCaution);
        return false;
    }

    /// <summary>A Handler puts a pen to a card, and it opens with room to write.</summary>
    private void OnPen(Entity<WGEsperCertificateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Page.Certificate == WGEsperCertificate.None || !_tags.HasTag(args.Used, Pen))
            return;

        args.Handled = true;
        if (!MayWrite(ent, args.User))
            return;

        ent.Comp.Writer = args.User;
        _ui.OpenUi(ent.Owner, WGEsperCertificateUiKey.Key, args.User);
        Show(ent);
    }

    private void OnEntry(Entity<WGEsperCertificateComponent> ent, ref WGEsperCertificateEntryMessage args)
    {
        if (ent.Comp.Writer != args.Actor || !MayWrite(ent, args.Actor))
            return;

        ent.Comp.Writer = null;
        Write(ent, args.Actor, args.Text);
    }

    /// <summary>
    /// Writes in a card, over whatever was there. It goes on the bearer's file too, so that their next card has it, unless
    /// they hold no certificate any more: then it is only ink.
    /// </summary>
    private void Write(Entity<WGEsperCertificateComponent> ent, EntityUid user, string text)
    {
        var page = ent.Comp.Page;
        var entry = WGEsperCertificates.Written(WGWrittenTextEvent.Apply(EntityManager, user, text));
        if (entry != page.Entry)
        {
            page.Entry = entry;
            page.EntryBy = entry == string.Empty ? string.Empty : Identity.Name(user, EntityManager);
            _register.Write(ent.Comp.ProfileId, page.Entry, page.EntryBy);
            _audio.PlayPvs(ent.Comp.WriteSound, ent);
            _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(user):player} wrote in the certificate of {page.Name}: {entry}");
        }

        Show(ent);
    }

    #endregion

    /// <summary>What a reader sees, and whether the card lies open.</summary>
    private void Show(Entity<WGEsperCertificateComponent> ent)
    {
        var open = _ui.IsUiOpen(ent.Owner, WGEsperCertificateUiKey.Key);
        var cut = ent.Comp.Page.Withdrawn != string.Empty;
        _appearance.SetData(ent, WGEsperCertificateVisuals.Cover, open
            ? cut ? WGEsperCertificateCover.OpenCut : WGEsperCertificateCover.Open
            : cut ? WGEsperCertificateCover.ClosedCut : WGEsperCertificateCover.Closed);
        if (open)
            _ui.SetUiState(ent.Owner, WGEsperCertificateUiKey.Key, ent.Comp.Page.Copy(GetNetEntity(ent.Comp.Writer)));
    }

    private void OnStartup(Entity<WGEsperCertificateComponent> ent, ref ComponentStartup args)
    {
        Show(ent);
    }

    private void OnOpened(Entity<WGEsperCertificateComponent> ent, ref BoundUIOpenedEvent args)
    {
        Show(ent);
    }

    private void OnClosed(Entity<WGEsperCertificateComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.Writer == args.Actor)
            ent.Comp.Writer = null;
        Show(ent);
    }

    private void OnExamined(Entity<WGEsperCertificateComponent> ent, ref ExaminedEvent args)
    {
        var page = ent.Comp.Page;
        if (!args.IsInDetailsRange || page.Certificate == WGEsperCertificate.None)
            return;

        args.PushText(page.Withdrawn != string.Empty
            ? Loc.GetString("wg-esper-certificate-examine-withdrawn", ("name", page.Name))
            : Loc.GetString("wg-esper-certificate-examine",
                ("name", page.Name), ("certificate", Loc.GetString(WGEsperCertificates.Key(page.Certificate)))));
    }
}
