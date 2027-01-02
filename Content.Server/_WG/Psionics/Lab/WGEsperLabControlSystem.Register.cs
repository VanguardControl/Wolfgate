using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._WG.Psionics.Academy;
using Content.Server._WG.Psionics.Persistence;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// The Espers' register at the console. Whoever has the console's access may read it, each on their own; a Handler signs
/// and asks for certificates back, and the Envoy answers them at the same desk.
/// </summary>
public sealed partial class WGEsperLabControlSystem
{
    [Dependency] private WGEsperCertificateSystem _certificates = default!;
    [Dependency] private WGEsperRegisterSystem _register = default!;

    /// <summary>How many plates out of five are nobody's luck.</summary>
    private const int BlindPass = 4;

    /// <summary>The difficulty at which Stillness is asked for: forty seconds.</summary>
    private const int StillPass = 2;

    /// <summary>The most names sent at once. Past that somebody has to search.</summary>
    private const int MaxRows = 200;

    private static readonly TimeSpan RegisterInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextRegister;

    private void InitializeRegister()
    {
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterOpenMessage>(OnRegisterOpen);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterSignMessage>(OnRegisterSign);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterPrintMessage>(OnRegisterPrint);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterAskMessage>(OnRegisterAsk);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterAnswerMessage>(OnRegisterAnswer);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperRegisterStrikeMessage>(OnRegisterStrike);
        SubscribeLocalEvent<WGEsperLabControlComponent, InteractUsingEvent>(OnCardLaid);
        SubscribeLocalEvent<WGEsperFileChangedEvent>(OnFileChanged);
    }

    #region What the lab sees

    /// <summary>What a trial showed goes on the file of whoever sat it, and of the Esper who saw another one through it.</summary>
    private void Prove(Entity<WGEsperLabControlComponent> ent, WGEsperTrial trial)
    {
        WGEsperProof? proof = trial.Kind switch
        {
            WGEsperTrialKind.Stillness when trial.Hits > 0 && trial.Difficulty >= StillPass => WGEsperProof.Stillness,
            WGEsperTrialKind.BlindPlate when trial.Hits >= BlindPass => WGEsperProof.BlindPlate,
            WGEsperTrialKind.ControlledCast when trial.Hits == trial.Rounds => WGEsperProof.ControlledCast,
            _ => null,
        };
        if (proof is not { } shown || !TryComp<WGPsionComponent>(trial.Subject, out var psion) || psion.Rank < 1)
            return;

        NoteFile(ent, trial.Subject, shown, _register.Saw(trial.Subject, shown));
        if (trial.Operator is { } by && by != trial.Subject)
            NoteFile(ent, by, WGEsperProof.Taught, _register.Saw(by, WGEsperProof.Taught));
    }

    /// <summary>A full reading in the chair. Every console that reaches the chair notes what came of it.</summary>
    public void RecordReading(EntityUid chair, EntityUid subject)
    {
        var result = _register.Saw(subject, WGEsperProof.Reading);
        var grid = Transform(chair).GridUid;
        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out var comp, out var xform))
        {
            if (grid != null && xform.GridUid == grid && _power.IsPowered(uid) && Offset(uid, chair).Length() <= comp.Range)
                NoteFile((uid, comp), subject, WGEsperProof.Reading, result);
        }
    }

    private void NoteFile(Entity<WGEsperLabControlComponent> ent, EntityUid who, WGEsperProof proof, WGEsperSeenResult result)
    {
        var line = result switch
        {
            WGEsperSeenResult.Opened => Loc.GetString("wg-esper-log-file-opened",
                ("name", Name(who)), ("number", WGEsperCertificates.Number(_register.Find(who)?.Number ?? 0))),
            WGEsperSeenResult.Noted => Loc.GetString("wg-esper-log-file-noted",
                ("name", Name(who)), ("proof", Loc.GetString(WGEsperCertificates.Key(proof)))),
            WGEsperSeenResult.Nameless when proof == WGEsperProof.Reading => Loc.GetString("wg-esper-log-file-nameless"),
            _ => null,
        };
        if (line == null)
            return;

        Note(ent, line);
        UpdateUi(ent);
    }

    #endregion

    #region Reading it

    private void OnRegisterOpen(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterOpenMessage args)
    {
        var search = args.Search.Trim();
        if (search.Length > WGEsperRegisterOpenMessage.MaxSearch)
            search = search[..WGEsperRegisterOpenMessage.MaxSearch];

        ent.Comp.Readers[args.Actor] = (args.Id, search);
        SendRegister(ent, args.Actor, true);
    }

    private void OnFileChanged(ref WGEsperFileChangedEvent args)
    {
        SendRegisters(true);
    }

    /// <summary>Who stands at the desk decides what can be done there, so an open file is kept fresh.</summary>
    private void UpdateRegister(TimeSpan now)
    {
        if (now < _nextRegister)
            return;

        _nextRegister = now + RegisterInterval;
        SendRegisters(false);
    }

    private void SendRegisters(bool rows)
    {
        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            foreach (var (reader, place) in comp.Readers.ToList())
            {
                if (rows || place.File != 0)
                    SendRegister((uid, comp), reader, rows);
            }
        }
    }

    private void SendRegister(Entity<WGEsperLabControlComponent> ent, EntityUid reader, bool rows)
    {
        if (!_ui.IsUiOpen(ent.Owner, WGEsperLabControlUiKey.Key, reader))
        {
            ent.Comp.Readers.Remove(reader);
            return;
        }

        var (open, search) = ent.Comp.Readers[reader];
        var message = new WGEsperRegisterMessage(false, null, 0, null);
        if (_power.IsPowered(ent) && _access.IsAllowed(reader, ent))
        {
            var found = rows
                ? _register.Files.Where(f => f.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)).Select(Row).OrderByDescending(r => r.Aboard).ToList()
                : null;
            message = new WGEsperRegisterMessage(true, found?.Take(MaxRows).ToList(), Math.Max(0, (found?.Count ?? 0) - MaxRows),
                _register.Find(open) is { } file ? View(ent, file, reader) : null);
        }

        _ui.ServerSendUiMessage(ent.Owner, WGEsperLabControlUiKey.Key, message, reader);
    }

    private WGEsperFileRow Row(WGEsperFile file)
    {
        return new WGEsperFileRow(file.Id, file.Name, file.Number, file.Certificate, Mark(file), _register.Aboard(file.Id));
    }

    private WGEsperFileMark Mark(WGEsperFile file)
    {
        return file.Asked != null ? WGEsperFileMark.Asked
            : _register.Next(file) != WGEsperCertificate.None ? WGEsperFileMark.Ready
            : file.Certificate != WGEsperCertificate.None ? WGEsperFileMark.None
            : file.Withdrawn != null ? WGEsperFileMark.Withdrawn
            : file.WrittenUp ? WGEsperFileMark.WrittenUp
            : WGEsperFileMark.None;
    }

    private WGEsperFileView View(Entity<WGEsperLabControlComponent> ent, WGEsperFile file, EntityUid reader)
    {
        var bearer = Bearer(ent, file.Id);
        return new WGEsperFileView
        {
            Id = file.Id,
            Number = file.Number,
            Name = file.Name,
            Species = file.Species,
            Certificate = file.Certificate,
            Mark = Mark(file),
            Seen = file.SeenDays(),
            Signer = file.Certificate is WGEsperCertificate.None or WGEsperCertificate.Astral ? string.Empty : file.Signer,
            Signed = file.Certificate is WGEsperCertificate.None or WGEsperCertificate.Astral ? string.Empty : WGEsperCertificates.Day(file.SignedAt),
            Entry = file.Certificate == WGEsperCertificate.None ? string.Empty : file.Entry,
            EntryBy = file.EntryBy,
            Withdrawn = file.Withdrawn is { } withdrawn ? WGEsperCertificates.Day(withdrawn.At) : string.Empty,
            WithdrawnBy = file.Withdrawn?.By ?? string.Empty,
            WithdrawnWith = file.Withdrawn?.With ?? string.Empty,
            AskedBy = file.Asked?.By ?? string.Empty,
            AskedWhy = file.Asked?.Why ?? string.Empty,
            AskedHere = file.Asked is { } asked && asked.Id == _register.Character(reader),
            WrittenUp = file.WrittenUp,
            Next = _register.Next(file),
            NoSign = _register.NoSign(file, reader, bearer) ?? string.Empty,
            NoPrint = _register.NoPrint(file, bearer) ?? string.Empty,
            NoAsk = _register.NoAsk(file, reader) ?? string.Empty,
            NoAgree = _register.NoAnswer(file, reader, true) ?? string.Empty,
            NoRefuse = _register.NoAnswer(file, reader, false) ?? string.Empty,
            NoStrike = _register.NoStrike(file, reader) ?? string.Empty,
        };
    }

    /// <summary>Whoever a file is about, if they are at the console now and show their own name.</summary>
    private EntityUid? Bearer(Entity<WGEsperLabControlComponent> ent, int id)
    {
        var grid = Transform(ent).GridUid;
        var query = EntityQueryEnumerator<WGPsionicCharacterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var character, out var xform))
        {
            if (character.ProfileId == id && grid != null && xform.GridUid == grid && Offset(ent, uid).Length() <= ent.Comp.Range
                && _mobs.IsAlive(uid) && _register.Shows(uid))
                return uid;
        }

        return null;
    }

    #endregion

    #region Writing in it

    /// <summary>Whether somebody may do anything with a file here.</summary>
    private bool AtDesk(Entity<WGEsperLabControlComponent> ent, EntityUid user, int id, [NotNullWhen(true)] out WGEsperFile? file)
    {
        file = null;
        if (!_power.IsPowered(ent) || !Cleared(ent, user))
            return false;

        file = _register.Find(id);
        return file != null;
    }

    private void Refuse(Entity<WGEsperLabControlComponent> ent, EntityUid user, string? why)
    {
        if (why != null)
            _popup.PopupEntity(why, ent, user, PopupType.SmallCaution);
    }

    private void OnRegisterSign(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterSignMessage args)
    {
        if (!AtDesk(ent, args.Actor, args.Id, out var file))
            return;

        var bearer = Bearer(ent, file.Id);
        if (!_register.Sign(file, args.Actor, bearer) || bearer is not { } body)
        {
            Refuse(ent, args.Actor, _register.NoSign(file, args.Actor, bearer));
            return;
        }

        var certificate = Loc.GetString(WGEsperCertificates.Key(file.Certificate));
        Note(ent, Loc.GetString("wg-esper-log-signed", ("handler", file.Signer), ("name", file.Name), ("certificate", certificate)));
        PrintCard(ent, file);
        _popup.PopupEntity(Loc.GetString("wg-esper-certificate-signed", ("handler", file.Signer), ("certificate", certificate)), body, body, PopupType.Medium);
        _popup.PopupCursor(Loc.GetString("wg-esper-certificate-room"), args.Actor, PopupType.Medium);
        UpdateUi(ent);
    }

    private void OnRegisterPrint(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterPrintMessage args)
    {
        if (!AtDesk(ent, args.Actor, args.Id, out var file) || _timing.CurTime < ent.Comp.NextPrint)
            return;

        var bearer = Bearer(ent, file.Id);
        if (_register.NoPrint(file, bearer) is { } why)
            Refuse(ent, args.Actor, why);
        else
            PrintCard(ent, file);
    }

    private void PrintCard(Entity<WGEsperLabControlComponent> ent, WGEsperFile file)
    {
        ent.Comp.NextPrint = _timing.CurTime + PrintDelay;
        _certificates.Print(file, Transform(ent).Coordinates);
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
    }

    private void OnRegisterAsk(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterAskMessage args)
    {
        if (!AtDesk(ent, args.Actor, args.Id, out var file))
            return;

        if (_register.Ask(file, args.Actor, args.Why))
            Note(ent, Loc.GetString("wg-esper-log-asked", ("handler", Identity.Name(args.Actor, EntityManager)), ("name", file.Name)));
        else
            Refuse(ent, args.Actor, _register.NoAsk(file, args.Actor));
        UpdateUi(ent);
    }

    private void OnRegisterAnswer(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterAnswerMessage args)
    {
        if (!AtDesk(ent, args.Actor, args.Id, out var file))
            return;

        var asker = file.Asked is { } asked && asked.Id == _register.Character(args.Actor);
        if (_register.Answer(file, args.Actor, args.Agree))
        {
            var who = Identity.Name(args.Actor, EntityManager);
            Note(ent, Loc.GetString(args.Agree ? "wg-esper-log-withdrawn" : asker ? "wg-esper-log-called-off" : "wg-esper-log-kept",
                ("envoy", who), ("handler", who), ("name", file.Name)));
        }
        else
        {
            Refuse(ent, args.Actor, _register.NoAnswer(file, args.Actor, args.Agree));
        }

        UpdateUi(ent);
    }

    private void OnRegisterStrike(Entity<WGEsperLabControlComponent> ent, ref WGEsperRegisterStrikeMessage args)
    {
        if (!AtDesk(ent, args.Actor, args.Id, out var file))
            return;

        if (_register.Strike(file, args.Actor))
            Note(ent, Loc.GetString("wg-esper-log-struck", ("handler", Identity.Name(args.Actor, EntityManager)), ("name", file.Name)));
        else
            Refuse(ent, args.Actor, _register.NoStrike(file, args.Actor));
        UpdateUi(ent);
    }

    /// <summary>A card laid on the console is looked up. One that no longer stands has its seal cut out.</summary>
    private void OnCardLaid(Entity<WGEsperLabControlComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<WGEsperCertificateComponent>(args.Used, out var card) || !_power.IsPowered(ent))
            return;

        args.Handled = true;
        var stands = _certificates.Check((args.Used, card));
        _popup.PopupEntity(Loc.GetString(stands ? "wg-esper-card-stands" : "wg-esper-card-cut"), ent, args.User, stands ? PopupType.Medium : PopupType.MediumCaution);
        Note(ent, Loc.GetString(stands ? "wg-esper-log-card-stands" : "wg-esper-log-card-cut", ("name", card.Page.Name)));
        UpdateUi(ent);
    }

    #endregion
}
