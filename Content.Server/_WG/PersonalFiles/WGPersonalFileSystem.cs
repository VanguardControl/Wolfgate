using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._Mono.Company;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Companies;
using Content.Server._WG.LobbyManifest;
using Content.Server._WG.Photography;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.Company;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.Access.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.PersonalFiles;

/// <summary>
/// Personal files. A character's file is read from the database when they arrive in the round, and each side that has it gets
/// a copy. This decides who may read or write in one; whatever shows a file asks <see cref="Read"/> and sends no more than
/// that. The register goes by the name a character arrived with, so a terminal lists that, and a body finds its file through
/// <see cref="TryGetFile"/> whatever it is disguised as. Something that names a person by what they carry, such as
/// the emergency card on a loose ID, has to go by the name on that card (<see cref="FilesNamed"/>).
/// </summary>
public sealed partial class WGPersonalFileSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;

    /// <summary>Everybody who arrived this round, by number.</summary>
    private readonly Dictionary<int, WGRoundFile> _files = new();
    private int _lastNumber;

    private Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>>? _spoken;

    /// <summary>How often a file is asked for before it stays empty for the round.</summary>
    private const int LoadAttempts = 2;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned, after: new[] { typeof(CompanySystem), typeof(WGCompanySystem) });
        SubscribeLocalEvent<RoundEndedEvent>(_ => SaveUnsaved());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => (_jobsByTitle, _spoken) = (null, null));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => OnCleanup());
        Subs.CVar(_cfg, WGPersonalFileCVars.Enabled, enabled => _enabled = enabled, true);
        InitializeOwn();
    }

    private void OnCleanup()
    {
        // What didn't reach the database before gets one more chance. The entries hold all it takes.
        SaveUnsaved();
        _files.Clear();
        _lastNumber = 0;
        _writing.Clear();
        _requests.Clear();
        _saves.Clear();
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        // Ship AIs and cyborgs play a character of the player's without being it.
        if (_enabled && HasComp<HumanoidAppearanceComponent>(args.Mob))
            Register(args);
    }

    /// <summary>
    /// Puts an arrival in the register and starts loading what is saved. A character who arrives again this round keeps the file
    /// they have.
    /// </summary>
    public WGRoundFile Register(PlayerSpawnCompleteEvent args)
    {
        var user = args.Player.UserId;
        int? slot = _preferences.TryGetCachedPreferences(user, out var preferences)
            && PhotoAlbumSystem.TryFindSlot(preferences, args.Profile, out var found)
                ? found
                : null;

        var use = slot is { } taken ? SlotUse(user, taken) : 0;
        var file = slot == null ? null : _files.Values.FirstOrDefault(other => other.User == user && other.Slot == slot && other.Use == use);
        var known = file != null;
        file ??= new WGRoundFile(++_lastNumber, user, slot) { Use = use };
        _files[file.Number] = file;

        var company = CompOrNull<CompanyComponent>(args.Mob)?.CompanyName.Id;
        file.Mob = args.Mob;
        EnsureComp<WGPersonalFileComponent>(args.Mob).Number = file.Number;

        // A covert company is listed by no side, so its members are filed with everybody else's fallback.
        file.Home = null;
        if (WGFileSidePrototype.For(company, _proto) is { } side)
        {
            file.Home = side.ID;
            file.Homes.Add(side.ID);
        }

        file.Subject = WGFileSubject.Of(args.Profile, file.Number, Name(args.Mob), Title(args.Mob, args.JobId, WGLobbyManifestSystem.IsCovert(company)),
            file.Public.FiledWith, WGPersonalFileFacts.Languages(args.Profile, Spoken(), _proto), _proto);

        if (known)
        {
            // On another side by now: that side gets a copy as well, even if no side had one before.
            if (file.Loaded && file.Home is { } now)
            {
                Copy(file, now).Written ??= file.Card?.Clone();
                Remember(file);
                ShowHolders(file);
            }

            return file;
        }

        if (slot is { } saved)
            _ = Load(file, saved, args.Player.Name);
        else
            Fill(file, new WGPersonalFileData());

        return file;
    }

    /// <summary>Everybody in the register as everybody knows them, by name. This is what a terminal lists.</summary>
    public List<WGPublicEntry> People()
    {
        return _files.Values.Select(file => file.Public).OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public bool TryGetFile(int number, [NotNullWhen(true)] out WGRoundFile? file)
    {
        return _files.TryGetValue(number, out file);
    }

    /// <summary>The file of the character a body arrived as, whatever it looks like or carries now.</summary>
    public bool TryGetFile(EntityUid body, [NotNullWhen(true)] out WGRoundFile? file)
    {
        file = null;
        return TryComp<WGPersonalFileComponent>(body, out var comp) && _files.TryGetValue(comp.Number, out file);
    }

    /// <summary>The files under a name, such as the one on an ID card. Two people can arrive with the same one.</summary>
    public List<WGRoundFile> FilesNamed(string name)
    {
        return _files.Values.Where(file => string.Equals(file.Public.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// The lines and answers on a character's emergency card: those ticked, as the file states them. The caller decides who gets
    /// to see it.
    /// </summary>
    public WGFileCard? CardOf(WGRoundFile file)
    {
        if (!_enabled || !_cfg.GetCVar(WGPersonalFileCVars.Card) || file.Card is not { } written)
            return null;

        return WGFileViews.Card(file.Subject, written, _proto);
    }

    /// <summary>Reads what is saved. The player may be gone by the time it is here; the file stays for the round all the same.</summary>
    private async Task Load(WGRoundFile file, int slot, string player)
    {
        WGStoredPersonalFile? stored = null;
        WGPersonalFileData? written = null;
        for (var attempt = 1; attempt <= LoadAttempts; attempt++)
        {
            try
            {
                stored = await InTurn(file.User, () => ReadStored(file.User, slot));
                written = WGPersonalFileRows.FromRow(stored?.File);
                if (file.Use != SlotUse(file.User, slot))
                {
                    // They were deleted meanwhile, and this may be the next character's.
                    stored = null;
                    written = null;
                    break;
                }

                // One saved from the lobby whose character isn't in the database yet. The lock hasn't been asked about it.
                if (stored == null && WaitingFor(file.User, slot) is { } waiting && !await _db.PersonalFilesLockedAsync(file.User.UserId))
                    written = waiting.File;

                break;
            }
            catch (Exception e)
            {
                written = null;
                Log.Error($"Failed to load the personal file of {player}, slot {slot}, attempt {attempt}: {e}");
            }
        }

        file.ProfileId = stored?.ProfileId;
        file.OldSides = WGPersonalFileRows.FiledWith(stored?.File);
        if (_files.GetValueOrDefault(file.Number) != file)
        {
            // The round ended meanwhile. An entry written before then still has to be saved.
            file.Loaded = true;
            SaveUnsaved(file);
            return;
        }

        foreach (var row in stored?.Entries ?? new())
        {
            // Others never read an earlier round's entry that the player hasn't decided on.
            if (row.State != (int) WGFileEntryState.Kept)
                continue;

            var entry = ToEntry(row);
            Copy(file, entry.Side).Entries.Add(entry);
        }

        foreach (var copy in file.Copies.Values)
        {
            copy.Entries.Sort((one, other) => one.Time.CompareTo(other.Time));
        }

        // Without an answer nobody knows what the player hid, so the file says nothing at all.
        if (written != null)
            Fill(file, written);

        foreach (var home in file.Homes)
        {
            Copy(file, home);
        }

        file.Loaded = true;
        SaveUnsaved(file);
    }

    /// <summary>Gives a copy of what the player wrote to their own side and those they added.</summary>
    private void Fill(WGRoundFile file, WGPersonalFileData written)
    {
        file.Loaded = true;

        // Nobody in the round reads the Private part, so it isn't kept here.
        written = written.Clone();
        WGPersonalFileRules.TakePrivate(written, _proto);
        file.Card = written.Clone();
        foreach (var side in WGFileSubject.Holders(file.Home, written.Sides, file.OldSides.Union(file.Homes).ToList(), _proto))
        {
            Copy(file, side).Written = written.Clone();
        }

        ShowHolders(file);
    }

    /// <summary>Puts the sides that hold what the player wrote in the public entry.</summary>
    private void ShowHolders(WGRoundFile file)
    {
        var holders = WGFileSidePrototype.All(_proto).Select(side => new ProtoId<WGFileSidePrototype>(side.ID))
            .Where(side => file.Copies.GetValueOrDefault(side)?.Written != null).ToList();
        file.Subject.Public = file.Public with { FiledWith = holders };
    }

    /// <summary>
    /// Has the database note the sides a character was filed with this round. They keep their copies for good. What fails is tried again
    /// at the round's end.
    /// </summary>
    private async void Remember(WGRoundFile file)
    {
        if (!file.Loaded)
            return;

        foreach (var home in file.Homes.Except(file.OldSides).ToArray())
        {
            try
            {
                if (await ProfileOf(file) is not { } profile)
                    return;

                await InTurn(file.User, async () =>
                {
                    await _db.AddPersonalFileSideAsync(profile, home);
                    return true;
                });
                if (!file.OldSides.Contains(home))
                    file.OldSides.Add(home);
            }
            catch (Exception e)
            {
                Log.Error($"Failed to note a side in the personal file of {file.User}: {e}");
            }
        }
    }

    /// <summary>
    /// The row of a file's character, looked up if their first save wasn't done when they arrived. Null once they are deleted, even if
    /// somebody else has the slot by now.
    /// </summary>
    private async Task<int?> ProfileOf(WGRoundFile file)
    {
        if (file.Slot is not { } slot || file.Use != SlotUse(file.User, slot))
            return null;

        if (file.ProfileId == null)
        {
            var profiles = await _db.GetProfileIdsAsync(file.User.UserId);
            if (file.Use == SlotUse(file.User, slot) && profiles.TryGetValue(slot, out var saved))
                file.ProfileId = saved;
        }

        return file.ProfileId;
    }

    /// <summary>What each species speaks, read from its body when first asked for.</summary>
    private Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>> Spoken()
    {
        if (_spoken != null)
            return _spoken;

        _spoken = new Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>>();
        foreach (var species in _proto.EnumeratePrototypes<SpeciesPrototype>())
        {
            if (_proto.TryIndex(species.Prototype, out var body) && body.TryComp<LanguageKnowledgeComponent>(out var knowledge, _factory))
                _spoken[species.ID] = new List<ProtoId<LanguagePrototype>>(knowledge.SpokenLanguages);
        }

        return _spoken;
    }

    /// <summary>A side's copy of a file, made if it has none.</summary>
    private static WGSideCopy Copy(WGRoundFile file, ProtoId<WGFileSidePrototype> side)
    {
        if (!file.Copies.TryGetValue(side, out var copy))
            file.Copies[side] = copy = new WGSideCopy();

        return copy;
    }

    /// <summary>The job somebody arrived with: the title on their card, else the job's name. A covert job isn't named.</summary>
    private string Title(EntityUid mob, string? jobId, bool covert)
    {
        if (_idCard.TryFindIdCard(mob, out var card) && !string.IsNullOrWhiteSpace(card.Comp.LocalizedJobTitle))
            return card.Comp.LocalizedJobTitle;

        return !covert && jobId != null && _proto.TryIndex<JobPrototype>(jobId, out var job)
            ? job.LocalizedName
            : Loc.GetString("wg-file-unknown-title");
    }
}
