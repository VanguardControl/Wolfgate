using System.Linq;
using Content.Server._WG.Bench;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.Bench;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Academy;

/// <summary>What came of the lab seeing an Esper do something.</summary>
public enum WGEsperSeenResult : byte
{
    /// <summary>Nothing for a file: it was there already, or there is no file to put it in.</summary>
    Nothing,

    /// <summary>They don't show their own name, so there is nobody to file it under.</summary>
    Nameless,

    /// <summary>A line on the file they already had.</summary>
    Noted,

    /// <summary>Their file was opened.</summary>
    Opened,
}

/// <summary>
/// Academy Arxum's register of Espers: what the lab has seen each of them do, the certificate they hold, and whether it
/// was taken back. A file belongs to the saved character, so it outlives the round and their time with the ASF. Only a
/// full reading in the scanner chair opens one, so nobody is on it who didn't sit down to be read. A side server only reads it.
/// </summary>
public sealed partial class WGEsperRegisterSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private WGJobCardSystem _cards = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGSideServerManager _side = default!;

    public static readonly ProtoId<WGJobCardPrototype> Handler = "WGAsfHandler";
    public static readonly ProtoId<WGJobCardPrototype> Envoy = "WGAsfEnvoy";
    private static readonly ProtoId<WGLawPrototype> Law = "WGLawUnsanctionedPractice";
    private static readonly ProtoId<WGLawPrototype> RogueLaw = "WGLawRogueEsper";

    private readonly Dictionary<int, WGEsperFile> _files = new();

    /// <summary>What the lab has seen this shift of Espers it hasn't read. It waits for a reading, and is lost without one.</summary>
    private readonly Dictionary<int, HashSet<WGEsperProof>> _waiting = new();

    /// <summary>The Espers who have blacked out this shift. Nothing above a Spark is signed for them until the next.</summary>
    private readonly HashSet<int> _blackouts = new();

    /// <summary>The Bench tickets this shift that charged somebody with practising without a certificate, or as a Rogue.</summary>
    private readonly Dictionary<int, int> _charged = new();

    /// <summary>Those of them that say Rogue Esper. Like the bounty, it lasts the shift.</summary>
    private readonly HashSet<int> _rogue = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicCharacterLoadedEvent>(OnLoaded);
        SubscribeLocalEvent<WGPsionicBlackoutEvent>(OnBlackout);
        SubscribeLocalEvent<WGPsionAstralEvent>(OnAstral);
        SubscribeLocalEvent<WGBenchTicketIssuedEvent>(OnTicket);
        SubscribeLocalEvent<WGBenchTicketPardonedEvent>(OnPardon);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        ReadAll();
    }

    #region Files

    /// <summary>Every file, by name.</summary>
    public IEnumerable<WGEsperFile> Files => _files.Values.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Id);

    public WGEsperFile? Find(int id)
    {
        return _files.GetValueOrDefault(id);
    }

    /// <summary>The file of whoever a body is, if there is one.</summary>
    public WGEsperFile? Find(EntityUid uid)
    {
        return Character(uid) is { } id ? Find(id) : null;
    }

    public int? Character(EntityUid uid)
    {
        return TryComp<WGPsionicCharacterComponent>(uid, out var character) && character.Loaded ? character.ProfileId : null;
    }

    /// <summary>Whether somebody shows their own name, and in flesh: the lab signs nothing for a mask or a machine.</summary>
    public bool Shows(EntityUid uid)
    {
        return Identity.Name(uid, EntityManager) == Name(uid) && !_bodies.IsMachine(uid);
    }

    private WGEsperFile Open(int id, EntityUid uid)
    {
        if (!_files.TryGetValue(id, out var file))
            _files[id] = file = new WGEsperFile(id);

        Describe(file, uid);
        return file;
    }

    /// <summary>Keeps the name and the species on a file as they are today. True if either had changed.</summary>
    private bool Describe(WGEsperFile file, EntityUid uid)
    {
        var name = Name(uid);
        var species = TryComp<HumanoidAppearanceComponent>(uid, out var looks)
            ? _humanoid.GetSpeciesRepresentation(looks.Species, looks.CustomSpeciesName)
            : file.Species;
        if (file.Name == name && file.Species == species)
            return false;

        file.Name = name;
        file.Species = species;
        return true;
    }

    private void Changed(WGEsperFile file)
    {
        if (file.Empty)
        {
            _files.Remove(file.Id);
            _unsaved.Remove(file.Id);
            _gone.Add(file.Id);
        }
        else
        {
            _gone.Remove(file.Id);
            _unsaved.Add(file.Id);
        }

        var ev = new WGEsperFileChangedEvent(file.Id);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>Takes somebody off the register altogether, for storytellers and tests.</summary>
    public bool Forget(int id)
    {
        if (!_files.TryGetValue(id, out var file))
            return false;

        file.Number = 0;
        ClearCharge(file);
        file.Seen.Clear();
        Changed(file);
        return true;
    }

    #endregion

    #region What the lab sees

    /// <summary>
    /// The lab has seen an awakened Esper do something. A full reading opens their file; anything seen before one waits
    /// for it, so a trial alone never gives anybody away.
    /// </summary>
    public WGEsperSeenResult Saw(EntityUid esper, WGEsperProof proof)
    {
        if (!Ready || _side.IsSide || !TryComp<WGPsionComponent>(esper, out var psion) || psion.Rank < 1 || Character(esper) is not { } id)
            return WGEsperSeenResult.Nothing;

        if (!Shows(esper))
            return WGEsperSeenResult.Nameless;

        var file = Find(id);
        if (file is { Number: > 0 })
        {
            if (!file.Seen.TryAdd(proof, DateTime.UtcNow))
                return WGEsperSeenResult.Nothing;

            Changed(file);
            return WGEsperSeenResult.Noted;
        }

        if (proof != WGEsperProof.Reading)
        {
            _waiting.GetOrNew(id).Add(proof);
            return WGEsperSeenResult.Nothing;
        }

        file = Open(id, esper);
        file.Number = NextNumber();
        file.Seen[proof] = DateTime.UtcNow;
        if (_waiting.Remove(id, out var waiting))
        {
            foreach (var other in waiting)
            {
                file.Seen[other] = DateTime.UtcNow;
            }
        }

        Changed(file);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(esper):player} was read by the lab and is on the Espers' register as {WGEsperCertificates.Number(file.Number)}");
        return WGEsperSeenResult.Opened;
    }

    private int NextNumber()
    {
        return _files.Values.Select(f => f.Number).DefaultIfEmpty().Max() + 1;
    }

    private void OnBlackout(ref WGPsionicBlackoutEvent args)
    {
        if (Character(args.Psion) is { } id && _blackouts.Add(id) && Find(id) is { } file)
        {
            var ev = new WGEsperFileChangedEvent(file.Id);
            RaiseLocalEvent(ref ev);
        }
    }

    #endregion

    #region Certificates

    /// <summary>Why nothing on the register can be changed on this server, or null if it can.</summary>
    private string? SideRefusal() => _side.IsSide ? Loc.GetString("wg-side-only-main") : null;

    /// <summary>What somebody could be signed for now, if it is more than they hold.</summary>
    public WGEsperCertificate Next(WGEsperFile file)
    {
        var earned = WGEsperCertificates.Earned(file.Seen.Keys);
        return !file.Astral && file.Number > 0 && earned > file.Certificate ? earned : WGEsperCertificate.None;
    }

    /// <summary>
    /// Why somebody can't sign a file now, or null if they can. The bearer is whoever of theirs stands at the desk.
    /// </summary>
    public string? NoSign(WGEsperFile file, EntityUid user, EntityUid? bearer)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (file.Astral)
            return Loc.GetString("wg-esper-register-no-astral");

        var next = Next(file);
        if (next == WGEsperCertificate.None)
            return Loc.GetString(file.Certificate == WGEsperCertificate.None ? "wg-esper-register-no-proof" : "wg-esper-register-no-more");

        if (!_cards.HasCard(user, Handler))
            return Loc.GetString("wg-esper-register-no-handler");

        if (Character(user) == file.Id)
            return Loc.GetString("wg-esper-register-no-own");

        if (next > WGEsperCertificate.Spark && _blackouts.Contains(file.Id))
            return Loc.GetString("wg-esper-register-no-blackout");

        return bearer == null ? Loc.GetString("wg-esper-register-no-bearer") : null;
    }

    /// <summary>A Handler signs for what an Esper has earned. It clears whatever was held against them.</summary>
    public bool Sign(WGEsperFile file, EntityUid user, EntityUid? bearer)
    {
        if (NoSign(file, user, bearer) != null)
            return false;

        file.Signed = Next(file);
        file.Signer = Identity.Name(user, EntityManager);
        file.SignedAt = DateTime.UtcNow;
        file.Withdrawn = null;
        file.Asked = null;
        ClearCharge(file);
        Changed(file);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(user):player} signed the {file.Signed} certificate of {ToPrettyString(bearer!.Value):target}");
        return true;
    }

    /// <summary>
    /// Puts what a Handler wrote in somebody's card on their file, for the next one to be printed with. False for somebody
    /// who holds no certificate.
    /// </summary>
    public bool Write(int id, string entry, string by)
    {
        if (Find(id) is not { } file || file.Certificate == WGEsperCertificate.None)
            return false;

        file.Entry = entry;
        file.EntryBy = by;
        Changed(file);
        return true;
    }

    /// <summary>Why a card can't be printed for somebody now, or null if it can.</summary>
    public string? NoPrint(WGEsperFile file, EntityUid? bearer)
    {
        if (file.Certificate == WGEsperCertificate.None)
            return Loc.GetString("wg-esper-register-no-card");

        return bearer == null ? Loc.GetString("wg-esper-register-no-bearer") : null;
    }

    /// <summary>Why somebody can't ask for a certificate back now, or null if they can.</summary>
    public string? NoAsk(WGEsperFile file, EntityUid user)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (file.Astral)
            return Loc.GetString("wg-esper-register-no-astral-back");

        if (file.Certificate == WGEsperCertificate.None)
            return Loc.GetString("wg-esper-register-no-card");

        return _cards.HasCard(user, Handler) ? null : Loc.GetString("wg-esper-register-no-handler-ask");
    }

    /// <summary>A Handler asks to take a certificate back. Nothing happens to it until the Envoy agrees.</summary>
    public bool Ask(WGEsperFile file, EntityUid user, string why)
    {
        why = why.Trim();
        if (NoAsk(file, user) != null || file.Asked != null || why.Length == 0 || Character(user) is not { } asker)
            return false;

        if (why.Length > WGEsperRegisterAskMessage.MaxWhy)
            why = why[..WGEsperRegisterAskMessage.MaxWhy];

        file.Asked = new WGEsperRequest(asker, Identity.Name(user, EntityManager), why);
        Changed(file);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(user):player} asked the Envoy to take back the certificate of {file.Name}: {why}");
        return true;
    }

    /// <summary>Why somebody can't answer a Handler's request, or null if they can. Whoever asked can only call it off.</summary>
    public string? NoAnswer(WGEsperFile file, EntityUid user, bool agree)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (file.Asked is not { } asked)
            return Loc.GetString("wg-esper-register-no-request");

        if (Character(user) == asked.Id)
            return agree ? Loc.GetString("wg-esper-register-no-envoy") : null;

        return _cards.HasCard(user, Envoy) ? null : Loc.GetString("wg-esper-register-no-envoy");
    }

    /// <summary>
    /// The Envoy's answer. Agreeing takes the certificate back, and with it what a Handler wrote in it and everything the
    /// lab had seen but the reading: the way to another one is the trials again and a Handler's name.
    /// </summary>
    public bool Answer(WGEsperFile file, EntityUid user, bool agree)
    {
        if (NoAnswer(file, user, agree) != null || file.Asked is not { } asked)
            return false;

        file.Asked = null;
        if (agree)
        {
            file.Withdrawn = new WGEsperWithdrawal(DateTime.UtcNow, asked.By, Identity.Name(user, EntityManager));
            file.Entry = file.EntryBy = string.Empty;
            foreach (var proof in file.Seen.Keys.Where(p => p != WGEsperProof.Reading).ToList())
            {
                file.Seen.Remove(proof);
            }
        }

        Changed(file);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
            $"{ToPrettyString(user):player} {(agree ? "agreed to" : "refused")} the request of {asked.By} to take back the certificate of {file.Name}: {asked.Why}");
        return true;
    }

    /// <summary>However somebody came to be Astral, it is on the register.</summary>
    private void OnAstral(ref WGPsionAstralEvent args)
    {
        if (!Ready || _side.IsSide || Character(args.Psion) is not { } id || (Find(id)?.Astral ?? false) == args.Astral)
            return;

        var file = Open(id, args.Psion);
        if (args.Astral)
        {
            if (file.Number == 0)
                file.Number = NextNumber();
            file.Seen[WGEsperProof.Pin] = DateTime.UtcNow;
            // Nobody takes a pin back at a desk, so what a Handler asked for before it goes too.
            file.Asked = null;
        }
        else
        {
            file.Seen.Remove(WGEsperProof.Pin);
        }

        Changed(file);
    }

    #endregion

    #region Judges and doctors

    /// <summary>
    /// What a judge or a doctor is told about somebody. Null for everyone the register has nothing to say about, a hidden
    /// Esper as much as an ordinary person, and for a masked one or a machine.
    /// </summary>
    public string? Standing(EntityUid uid)
    {
        if (Find(uid) is not { } file || !Shows(uid))
            return null;

        if (file.Certificate != WGEsperCertificate.None)
        {
            return Loc.GetString(file.Astral ? "wg-esper-standing-astral" : "wg-esper-standing-sanctioned",
                ("certificate", Loc.GetString(WGEsperCertificates.Key(file.Certificate))), ("signer", file.Signer));
        }

        if (file.WrittenUp && _rogue.Any(t => _charged.GetValueOrDefault(t) == file.Id))
            return Loc.GetString("wg-esper-standing-rogue");

        if (file.Withdrawn is { } withdrawn)
            return Loc.GetString("wg-esper-standing-withdrawn", ("day", WGEsperCertificates.Day(withdrawn.At)));

        return file.WrittenUp ? Loc.GetString("wg-esper-standing-charged") : null;
    }

    /// <summary>Whoever is charged goes on file, Esper or not, so a charge can't be used to find out which they are.</summary>
    private void OnTicket(ref WGBenchTicketIssuedEvent args)
    {
        if (!Ready || _side.IsSide || args.Requests.All(r => r.Law != Law.Id && r.Law != RogueLaw.Id) || Character(args.Ticket.Body) is not { } id)
            return;

        _charged[args.Ticket.Number] = id;
        if (args.Requests.Any(r => r.Law == RogueLaw.Id))
            _rogue.Add(args.Ticket.Number);

        var file = Open(id, args.Ticket.Body);
        if (file.WrittenUp || file.Certificate != WGEsperCertificate.None)
            return;

        file.WrittenUp = true;
        Changed(file);
    }

    private void OnPardon(ref WGBenchTicketPardonedEvent args)
    {
        _rogue.Remove(args.Ticket.Number);
        if (!_charged.Remove(args.Ticket.Number, out var id) || _charged.ContainsValue(id) || Find(id) is not { WrittenUp: true } file)
            return;

        file.WrittenUp = false;
        Changed(file);
    }

    private void ClearCharge(WGEsperFile file)
    {
        file.WrittenUp = false;
        _rogue.RemoveWhere(t => _charged.GetValueOrDefault(t) == file.Id);
    }

    /// <summary>Why somebody can't strike the charge off a file now, or null if they can.</summary>
    public string? NoStrike(WGEsperFile file, EntityUid user)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (!file.WrittenUp)
            return Loc.GetString("wg-esper-register-no-charge");

        if (!_cards.HasCard(user, Handler))
            return Loc.GetString("wg-esper-register-no-handler-strike");

        return Character(user) == file.Id ? Loc.GetString("wg-esper-register-no-own-strike") : null;
    }

    /// <summary>A Handler strikes a charge out. In a later shift it is how somebody who was never an Esper gets off the register.</summary>
    public bool Strike(WGEsperFile file, EntityUid user)
    {
        if (NoStrike(file, user) != null)
            return false;

        ClearCharge(file);
        Changed(file);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(user):player} struck the charge of practising without a certificate off the file of {file.Name}");
        return true;
    }

    #endregion
}

/// <summary>Broadcast when something on an Esper's file has changed, or the file is gone.</summary>
[ByRefEvent]
public readonly record struct WGEsperFileChangedEvent(int Id);
