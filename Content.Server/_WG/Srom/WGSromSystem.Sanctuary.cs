using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._WG.Photography;
using Content.Server._WG.TitleScreen;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Srom;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Srom;

/// <summary>Server-only link to the profile that actually spawned this Skrell.</summary>
[RegisterComponent]
public sealed partial class WGSromOwnerComponent : Component
{
    public NetUserId User;
    public int ProfileId;
    public bool Resolving;
#if DEBUG
    public bool Rehearsal;
#endif
}

public sealed partial class WGSromSystem
{
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IResourceManager _resources = default!;

    private sealed record Memory(int X, int Y, WGSromBrush Kind,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Petals = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Heart = null);
    private sealed record Sanctuary(int Version, int Palette, WGSromForm Form, Memory[] Garden);

    /// <summary>Resolve once at spawn. A name, current slot or visiting mind cannot identify a sanctuary.</summary>
    private async void Identify(PlayerSpawnCompleteEvent ev)
    {
        var body = ev.Mob;
        var user = ev.Player.UserId;
        if (!Enabled || !IsSpecies(body, "Skrell") ||
            !_preferences.TryGetCachedPreferences(user, out var prefs) ||
            !PhotoAlbumSystem.TryFindSlot(prefs, ev.Profile, out var slot))
            return;

        var owner = EnsureComp<WGSromOwnerComponent>(body);
        owner.User = user;
        owner.ProfileId = 0;
        owner.Resolving = true;
        try
        {
            var profiles = await _db.GetProfileIdsAsync(user.UserId);
            if (profiles.TryGetValue(slot, out var id) && !TerminatingOrDeleted(body) &&
                TryComp<WGSromOwnerComponent>(body, out var current) && current == owner && owner.User == user)
                owner.ProfileId = id;
        }
        catch (Exception error)
        {
            Log.Error($"Could not resolve the Srom profile. {error}");
        }
        finally
        {
            owner.Resolving = false;
        }
    }

    private ResPath? Address(EntityUid body)
    {
        if (!TryComp<WGSromOwnerComponent>(body, out var owner) ||
            !TryComp<ActorComponent>(body, out var actor) || actor.PlayerSession.UserId != owner.User)
            return null;
#if DEBUG
        if (owner.Rehearsal && _cfg.GetCVar(WGSromCVars.Rehearsal))
            return new ResPath("/srom/rehearsal.json");
#endif
        return owner.ProfileId > 0
            ? new ResPath($"/srom/{owner.User.UserId:N}-{owner.ProfileId}.json")
            : null;
    }

    private static bool InGarden(int x, int y) => x is >= -12 and <= 12 && y is >= -9 and <= 9;

    /// <summary>Reject damaged or future saves as a whole, including duplicate or unknown tiles.</summary>
    private static bool ValidGarden(Sanctuary? save)
    {
        if (save is not { Version: 1 or 2, Garden: { Length: <= Limit } } ||
            save.Palette < 0 || save.Palette >= Waters.Length || !Enum.IsDefined(save.Form))
            return false;
        var occupied = new HashSet<Vector2i>();
        foreach (var item in save.Garden)
        {
            if (item == null || !InGarden(item.X, item.Y) || !occupied.Add(new Vector2i(item.X, item.Y)))
                return false;
            if (save.Version == 2 && item.Kind == WGSromBrush.Bloom)
            {
                if (item.Petals is not (>= 0 and <= 0xffffff) || item.Heart is not (>= 0 and <= 0xffffff))
                    return false;
                continue;
            }
            if (item.Petals != null || item.Heart != null ||
                item.Kind is not (WGSromBrush.Lotus or WGSromBrush.Willow or WGSromBrush.Lantern) &&
                !(save.Version == 2 && item.Kind == WGSromBrush.Pearl))
                return false;
        }
        return true;
    }

    /// <summary>Load before sleep. An unavailable record gives a temporary dream, never a replacement save.</summary>
    private bool OpenSanctuary(Pool pool)
    {
        var host = pool.Host.Body;
        if (TryComp<WGSromOwnerComponent>(host, out var owner) && owner.Resolving)
        {
            _popup.PopupEntity(Loc.GetString("wg-srom-loading"), host, host);
            return false;
        }

        if (Address(host) is { } path)
        {
            if (_pools.Any(active => active.File == path))
            {
                _popup.PopupEntity(Loc.GetString("wg-srom-busy"), host, host);
                return false;
            }

            var dir = _resources.UserData;
            try
            {
                if (WGSafeFile.Pick(dir, path) is { } existing)
                {
                    using var stream = dir.OpenRead(existing);
                    if (stream.Length is <= 0 or > 8192)
                        throw new InvalidDataException("Unexpected size.");
                    var saved = JsonSerializer.Deserialize<Sanctuary>(stream);
                    if (saved == null || !ValidGarden(saved))
                        throw new InvalidDataException("Unknown sanctuary format or invalid garden.");
                    pool.Palette = saved.Palette;
                    pool.Host.Form = saved.Form;
                    pool.Restore = saved.Garden;
                }
                pool.File = path;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                Log.Warning($"Leaving the Srom save untouched. {error.Message}");
            }
        }
        _popup.PopupEntity(Loc.GetString("wg-srom-temporary"), host, host, PopupType.Large);
        return true;
    }

    /// <summary>Write the bounded set of choices immediately. Round shutdown needs no live entities or pending task.</summary>
    private void Remember(Pool pool)
    {
        if (pool.File is not { } file || pool.Host.Avatar is not { } host)
            return;
        var garden = pool.Plants.Values.Select(p => p.Record).ToArray();
        var save = new Sanctuary(2, pool.Palette, pool.Host.Form, garden);
        try
        {
            var dir = _resources.UserData;
            dir.CreateDir(new ResPath("/srom"));
            WGSafeFile.Write(dir, file, JsonSerializer.Serialize(save));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning($"Could not save a sanctuary. {error.Message}");
            pool.File = null;
            _popup.PopupEntity(Loc.GetString("wg-srom-write-failed"), host, host, PopupType.Large);
        }
    }
}
