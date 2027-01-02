using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Ways;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Persistence;

/// <summary>
/// Keeps a psion a psion between rounds: loads a spawned character's saved psionics, writes them back as they change,
/// and forgets them when psionics is taken for good. A body can also come back out of a zone's file, or from the other
/// server, with whatever it was when it left: there too the record says what its character is.
/// </summary>
public sealed partial class WGPsionicPersistenceSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private WGPsionicPathwaysSystem _pathways = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicProgressionSystem _progression = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    /// <summary>The last write queued for each character, so a character's writes land in order.</summary>
    private readonly Dictionary<int, Task> _writes = new();

    /// <summary>The last record written for each character this round. Null for one whose psionics was taken for good.</summary>
    private readonly Dictionary<int, WolfgatePsion?> _latest = new();

    /// <summary>The face of each character who has come aboard this round, as they were made.</summary>
    private readonly Dictionary<int, WGEsperPortrait> _portraits = new();

    private TimeSpan _nextSave;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
        SubscribeLocalEvent<WGPsionicCharacterComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<WGPsionForgottenEvent>(OnForgotten);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _latest.Clear();
        _portraits.Clear();
    }

    /// <summary>A photograph of a character, whatever body they are in by now. Null for one nobody has joined as this round.</summary>
    public WGEsperPortrait? Portrait(int profileId)
    {
        return _portraits.GetValueOrDefault(profileId);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextSave)
            return;

        _nextSave = _timing.CurTime + SaveInterval;
        SaveAll(unsavedOnly: true);

        foreach (var (profile, task) in _writes.ToList())
        {
            if (task.IsCompleted)
                _writes.Remove(profile);
        }
    }

    private void OnPlayerSpawn(PlayerSpawnCompleteEvent args)
    {
        if (!_cfg.GetCVar(WGPsionicPersistenceCVars.Persistence)
            || !_preferences.TryGetCachedPreferences(args.Player.UserId, out var preferences)
            || !preferences.TryIndexOfCharacter(args.Profile, out var slot))
            return;

        EnsureComp<WGPsionicCharacterComponent>(args.Mob).Loaded = false;
        Read(args.Mob, args.Player.UserId, slot);
    }

    /// <summary>
    /// A player gets into a body whose record hasn't been read: one out of a file, or one they had before their last. A side
    /// server looks every time, since the same character may have been on the main one while their player was away.
    /// </summary>
    private void OnPlayerAttached(Entity<WGPsionicCharacterComponent> ent, ref PlayerAttachedEvent args)
    {
        if (ent.Comp.ProfileId != 0 && !ent.Comp.Reading && (!ent.Comp.Loaded || _side.IsSide)
            && _cfg.GetCVar(WGPsionicPersistenceCVars.Persistence))
            Read(ent, args.Player.UserId, null);
    }

    /// <summary>Finds whose body it is, then makes it what their character's record says.</summary>
    /// <param name="spawned">The slot of the character it has just spawned as. Null for a body that knows whose it is.</param>
    private async void Read(EntityUid mob, NetUserId user, int? spawned)
    {
        try
        {
            // There from the first tick, so whoever waits on the record knows one is being read.
            Comp<WGPsionicCharacterComponent>(mob).Reading = true;
            var profileIds = await _db.GetProfileIdsAsync(user.UserId);
            if (TerminatingOrDeleted(mob) || !TryComp<WGPsionicCharacterComponent>(mob, out var character) || !StillTheirs(mob, user))
                return;

            // Somebody else may have got into the body, and it isn't for them to read or write.
            var slot = spawned ?? profileIds.FirstOrNull(p => p.Value == character.ProfileId)?.Key;
            if (slot == null || !profileIds.TryGetValue(slot.Value, out var profileId))
                return;

            character.ProfileId = profileId;
            if (_preferences.TryGetCachedPreferences(user, out var preferences)
                && preferences.Characters.TryGetValue(slot.Value, out var profile) && profile is HumanoidCharacterProfile face)
                _portraits[profileId] = WGEsperPortrait.Of(face, _markings);

            // What another body of theirs has done is in the record before this one reads it.
            Outgrow(mob, profileId);
            await Settle(_writes.GetValueOrDefault(profileId));
            var row = await _db.GetPsionAsync(profileId);
            if (TerminatingOrDeleted(mob)
                || !TryComp(mob, out character)
                || character.ProfileId != profileId
                || !StillTheirs(mob, user))
                return;

            // On a side server, which writes nothing, whatever a storyteller changed stays until the main one has saved something new.
            var said = JsonSerializer.Serialize(row);
            if (spawned == null && character.Loaded && character.Said == said)
            {
                Loaded(mob, profileId, false);
                return;
            }

            character.Said = said;

            // The trait makes a latent of whoever has it, with or without a record.
            if (row == null && spawned == null && HasComp<WGPsionComponent>(mob) && HasComp<WGStillMindComponent>(mob))
                row = Snapshot(profileId, new WGPsionComponent());

            // A character made Synthetic since keeps their record, and nobody writes over it.
            if (row != null && Apply(mob, row) == null)
                _pathways.Await(mob, new WGPsionicMemory(profileId, user, row), false);
            // Psionics was taken from them while the body was away, or given on a side server, which keeps nothing.
            else if (row == null && spawned == null && HasComp<WGPsionComponent>(mob))
            {
                character.Forgetting = true;
                RemComp<WGPsionComponent>(mob);
            }

            character.Loaded = true;
            Loaded(mob, profileId, spawned != null);
        }
        catch (Exception e)
        {
            Log.Error($"Loading the psionics of {user} threw: {e}");
        }
        finally
        {
            if (TryComp<WGPsionicCharacterComponent>(mob, out var read))
            {
                read.Reading = false;
                // No saved character was found for the body: it is nobody's to keep.
                if (read.ProfileId == 0)
                    RemComp<WGPsionicCharacterComponent>(mob);
            }
        }
    }

    /// <summary>
    /// The other bodies of a character stop being theirs to write for: each saves what it has left to save, and is read again
    /// if they go back to it.
    /// </summary>
    private void Outgrow(EntityUid mob, int profileId)
    {
        var query = AllEntityQuery<WGPsionicCharacterComponent>();
        while (query.MoveNext(out var uid, out var character))
        {
            if (uid == mob || character.ProfileId != profileId || !character.Loaded)
                continue;

            if (TryComp<WGPsionComponent>(uid, out var psion) && psion.Unsaved)
                Save(character, psion);

            character.Loaded = false;
        }
    }

    /// <summary>False when another player has taken the body since it spawned.</summary>
    private bool StillTheirs(EntityUid mob, NetUserId user)
    {
        return !TryComp<ActorComponent>(mob, out var actor) || actor.PlayerSession.UserId == user;
    }

    private void OnRemoved(ref WGPsionRemovedEvent args)
    {
        if (!TryComp<WGPsionicCharacterComponent>(args.Psion, out var character))
            return;

        if (character.Forgetting)
        {
            character.Forgetting = false;
            return;
        }

        if (TryComp<WGPsionComponent>(args.Psion, out var psion) && psion.Unsaved)
            Save(character, psion);
    }

    private void OnForgotten(ref WGPsionForgottenEvent args)
    {
        if (!TryComp<WGPsionicCharacterComponent>(args.Psion, out var character))
            return;

        character.Forgetting = true;
        var profileId = character.ProfileId;
        _latest[profileId] = null;
        Queue(profileId, () => _db.DeletePsionAsync(profileId));
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PostRound)
            SaveAll(unsavedOnly: false);
    }

    /// <summary>Writes every loaded psion, or only those that changed since their last write.</summary>
    private void SaveAll(bool unsavedOnly)
    {
        if (!_cfg.GetCVar(WGPsionicPersistenceCVars.Persistence))
            return;

        var query = EntityQueryEnumerator<WGPsionComponent, WGPsionicCharacterComponent>();
        while (query.MoveNext(out _, out var psion, out var character))
        {
            if (!unsavedOnly || psion.Unsaved)
                Save(character, psion);
        }
    }

    /// <summary>Queues a write of one psion. Null when persistence is off or their record hasn't been read yet.</summary>
    private Task? Save(WGPsionicCharacterComponent character, WGPsionComponent psion)
    {
        if (!character.Loaded || !_cfg.GetCVar(WGPsionicPersistenceCVars.Persistence))
            return null;

        var row = Snapshot(character.ProfileId, psion);
        psion.Unsaved = false;
        _latest[character.ProfileId] = row;
        return Queue(character.ProfileId, () => _db.SavePsionAsync(row));
    }

    /// <summary>Writes a body's psionics now. Null when it has no saved character, isn't a psion, or isn't loaded yet.</summary>
    public Task? Save(EntityUid mob)
    {
        return TryComp<WGPsionicCharacterComponent>(mob, out var character) && TryComp<WGPsionComponent>(mob, out var psion)
            ? Save(character, psion)
            : null;
    }

    /// <summary>Marks a body as a saved character's, as a spawn does, with its record already read.</summary>
    /// <param name="arrived">False for somebody who was aboard already in another body.</param>
    public void SetCharacter(EntityUid mob, int profileId, bool arrived = true)
    {
        var character = EnsureComp<WGPsionicCharacterComponent>(mob);
        character.ProfileId = profileId;
        character.Loaded = true;
        Loaded(mob, profileId, arrived);
    }

    /// <summary>What a body's person is now. Null for somebody with no saved character who isn't an Esper.</summary>
    public WGPsionicMemory? Remember(EntityUid body, NetUserId? user)
    {
        var profileId = TryComp<WGPsionicCharacterComponent>(body, out var character) ? character.ProfileId : 0;
        var record = TryComp<WGPsionComponent>(body, out var psion) ? Snapshot(profileId, psion) : null;
        return profileId == 0 && record == null ? null : new WGPsionicMemory(profileId, user, record);
    }

    /// <summary>The newest record there is of a remembered character: a body that still has it, the last one written, or their own memory of it.</summary>
    public WolfgatePsion? Latest(WGPsionicMemory memory)
    {
        if (memory.ProfileId == 0)
            return memory.Record;

        var query = AllEntityQuery<WGPsionComponent, WGPsionicCharacterComponent>();
        while (query.MoveNext(out _, out var psion, out var character))
        {
            if (character.ProfileId == memory.ProfileId && character.Loaded)
                return Snapshot(memory.ProfileId, psion);
        }

        return _latest.TryGetValue(memory.ProfileId, out var row) ? row : memory.Record;
    }

    /// <summary>Makes a body the only one that is a character's. Any other they had is nobody's now, and no Esper.</summary>
    public void Move(EntityUid body, int profileId)
    {
        var query = AllEntityQuery<WGPsionicCharacterComponent>();
        while (query.MoveNext(out var uid, out var character))
        {
            if (uid == body || character.ProfileId != profileId)
                continue;

            RemComp<WGPsionComponent>(uid);
            RemCompDeferred<WGPsionicCharacterComponent>(uid);
        }

        SetCharacter(body, profileId, false);
    }

    /// <summary>A body is no longer its character's.</summary>
    public void Leave(EntityUid body)
    {
        RemComp<WGPsionicCharacterComponent>(body);
    }

    private void Loaded(EntityUid mob, int profileId, bool arrived)
    {
        var ev = new WGPsionicCharacterLoadedEvent(mob, profileId, arrived);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>The record a psion would be saved as.</summary>
    public static WolfgatePsion Snapshot(int profileId, WGPsionComponent psion)
    {
        return new WolfgatePsion
        {
            ProfileId = profileId,
            Rank = psion.Rank,
            PrimaryDiscipline = psion.Primary?.Id,
            SecondaryDiscipline = psion.Secondary?.Id,
            Affinity = psion.Affinity?.Id,
            Experience = psion.Experience,
            Colour = psion.Colour.ToHex(),
            Keystones = string.Join(',', psion.Keystones.Select(k => k.Id)),
            UndercurrentBarred = psion.UndercurrentBarred,
            Practice = WGPsionicPractice.Write(psion.Practice),
            Astral = psion.Astral,
        };
    }

    /// <summary>Makes a body the psion a saved record describes. Null for a machine.</summary>
    public Entity<WGPsionComponent>? Apply(EntityUid mob, WolfgatePsion row)
    {
        var primary = Discipline(row.PrimaryDiscipline);
        var secondary = Discipline(row.SecondaryDiscipline);
        if (_psionics.MakePsion(mob, row.Rank, primary, secondary) is not { } ent)
            return null;

        if (ent.Comp.Primary != primary || ent.Comp.Secondary != secondary)
            _psionics.SetDisciplines(ent, primary, secondary);

        ent.Comp.Affinity = Discipline(row.Affinity);
        ent.Comp.Experience = Math.Max(0f, row.Experience);
        if (Color.TryFromHex(row.Colour, out var colour))
            ent.Comp.Colour = colour;

        _psionics.SetUndercurrentBarred(ent, row.UndercurrentBarred);
        var keystones = row.Keystones.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var keystone in ent.Comp.Keystones.Where(k => !keystones.Contains(k.Id)).ToList())
        {
            _psionics.RevokeKeystone(ent, keystone);
        }

        foreach (var keystone in keystones)
        {
            if (_proto.HasIndex<WGPsionicPowerPrototype>(keystone))
                _psionics.GrantKeystone(ent, keystone);
        }

        ent.Comp.Practice.Clear();
        foreach (var (id, left) in WGPsionicPractice.Read(row.Practice))
        {
            if (ent.Comp.Powers.Contains(id))
                ent.Comp.Practice[id] = left;
        }

        _psionics.SetAstral(ent, row.Astral);
        _progression.Grant(ent, 0f);
        ent.Comp.Unsaved = false;
        Dirty(ent);
        var ev = new WGPsionRememberedEvent(mob);
        RaiseLocalEvent(mob, ref ev);
        return ent;
    }

    private ProtoId<WGPsionicDisciplinePrototype>? Discipline(string? id)
    {
        return id != null && _proto.HasIndex<WGPsionicDisciplinePrototype>(id) ? id : null;
    }

    /// <summary>Runs a write after the character's last one. A side server writes none: the record is the main server's.</summary>
    private Task Queue(int profileId, Func<Task> write)
    {
        if (_side.IsSide)
            return Task.CompletedTask;

        _writes.TryGetValue(profileId, out var previous);
        var task = Chain(previous, write);
        _writes[profileId] = task;
        return task;
    }

    /// <summary>Waits for a write, if there is one. One that failed has logged it.</summary>
    private static async Task Settle(Task? write)
    {
        if (write == null)
            return;

        try
        {
            await write;
        }
        catch
        {
            // Its own business.
        }
    }

    private async Task Chain(Task? previous, Func<Task> write)
    {
        await Settle(previous);
        try
        {
            await write();
        }
        catch (Exception e)
        {
            Log.Error($"Writing a psion's record threw: {e}");
            throw;
        }
    }
}

/// <summary>Raised on a body that a saved record has just made the psion it was.</summary>
[ByRefEvent]
public readonly record struct WGPsionRememberedEvent(EntityUid Psion);

/// <summary>Broadcast once a body's saved character is known and its record has been read, whether or not there was one.</summary>
[ByRefEvent]
public readonly record struct WGPsionicCharacterLoadedEvent(EntityUid Mob, int ProfileId, bool Arrived);
