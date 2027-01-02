using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// Coherency, which belongs to two saved characters and stays with them from round to round. It grows from care that is
/// finished and work that is shared, never from standing near each other, and at least one of the two has to be an Esper.
/// Together they recover sooner, are studied better and hold each other longer. Only the two of them are told.
/// </summary>
public sealed partial class WGCoherencySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGSideServerManager _side = default!;

    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private sealed class Bond
    {
        public float Strength;
        public float Earned;
        public TimeSpan Next;
        public bool Unsaved;
    }

    /// <summary>Every bond read since the server started. What is here is newer than what is saved.</summary>
    private readonly Dictionary<(int First, int Second), Bond> _bonds = new();

    private readonly Dictionary<int, HashSet<int>> _partners = new();

    /// <summary>The body each character has this round, once their bonds have been read.</summary>
    private readonly Dictionary<int, EntityUid> _present = new();

    private Task _writes = Task.CompletedTask;
    private TimeSpan _nextSave;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicCharacterLoadedEvent>(OnLoaded);
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPowerUsed);
        SubscribeLocalEvent<WGPsionicCharacterComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextSave)
            return;

        _nextSave = _timing.CurTime + SaveInterval;
        SaveAll();
    }

    #region What it gives

    /// <summary>What two people's work together is multiplied by. 1 for strangers.</summary>
    public float Factor(EntityUid one, EntityUid other)
    {
        return Find(one, other) is { } bond ? WGCoherency.Factor(bond.Strength, _cfg.GetCVar(WGPsionicsCVars.CoherencyBonus)) : 1f;
    }

    /// <summary>The same for the best of somebody's partners who is awake and near them now.</summary>
    public float Near(EntityUid uid)
    {
        var best = 1f;
        if (Character(uid) is not { } self || !_partners.TryGetValue(self, out var partners))
            return best;

        var range = _cfg.GetCVar(WGPsionicsCVars.CoherencyRange);
        foreach (var partner in partners)
        {
            if (_present.TryGetValue(partner, out var body) && Character(body) == partner && _blocker.CanConsciouslyPerformAction(body)
                && _transform.InRange(uid, body, range))
                best = Math.Max(best, Factor(uid, body));
        }

        return best;
    }

    /// <summary>How strong a bond is, from 0 to 100.</summary>
    public float Strength(EntityUid one, EntityUid other)
    {
        return Find(one, other)?.Strength ?? 0f;
    }

    #endregion

    #region How it grows

    /// <summary>Somebody has been looked after: a session seen through, a test finished, a hurt eased with a Handler at the bed.</summary>
    public bool Care(EntityUid carer, EntityUid esper)
    {
        return Grow(carer, esper, _cfg.GetCVar(WGPsionicsCVars.CoherencyCare));
    }

    /// <summary>Two people have done something together.</summary>
    public bool Work(EntityUid one, EntityUid other)
    {
        return Grow(one, other, _cfg.GetCVar(WGPsionicsCVars.CoherencyWork));
    }

    private bool Grow(EntityUid one, EntityUid other, float amount)
    {
        if (amount <= 0f || _side.IsSide || !_cfg.GetCVar(WGPsionicsCVars.Enabled) || !_cfg.GetCVar(WGPsionicsCVars.Progression)
            || !HasComp<WGPsionComponent>(one) && !HasComp<WGPsionComponent>(other)
            || Make(one, other) is not { } bond || _timing.CurTime < bond.Next)
            return false;

        amount = Math.Min(amount, _cfg.GetCVar(WGPsionicsCVars.CoherencyCap) - bond.Earned);
        if (amount <= 0f || bond.Strength >= WGCoherency.Max)
            return false;

        bond.Earned += amount;
        bond.Next = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.CoherencyRest)));
        var before = WGCoherency.Step(bond.Strength);
        Put(bond, bond.Strength + amount);
        if (WGCoherency.Step(bond.Strength) is var step && step > before)
        {
            Tell(one, other, step);
            Tell(other, one, step);
        }

        return true;
    }

    /// <summary>Sets a bond to a strength, for storytellers and tests. False if either isn't a saved character.</summary>
    public bool Set(EntityUid one, EntityUid other, float strength)
    {
        if (!float.IsFinite(strength) || Make(one, other) is not { } bond)
            return false;

        Put(bond, strength);
        return true;
    }

    private static void Put(Bond bond, float strength)
    {
        bond.Strength = Math.Clamp(strength, 0f, WGCoherency.Max);
        bond.Unsaved = true;
    }

    /// <summary>A power used for somebody: a gentle one on another person, or a Hold that keeps the dying here.</summary>
    private void OnPowerUsed(ref WGPsionicPowerUsedEvent args)
    {
        if (args.Target is { } target && Supports(args.Psion, args.Power, target))
            Work(args.Psion, target);
    }

    /// <summary>Whether a power is being used for the person it is used on.</summary>
    public bool Supports(EntityUid user, WGPsionicPowerPrototype power, EntityUid target)
    {
        return target != user && _bodies.IsLivingMind(target) && (!power.Hostile || power.HelpsDying && _bodies.IsIncapacitated(target));
    }

    #endregion

    #region Who knows

    private void Tell(EntityUid to, EntityUid about, int step)
    {
        _chat.Private(to, Loc.GetString($"wg-psionics-coherency-{step}", ("name", _chat.Escape(Identity.Name(about, EntityManager, to)))));
    }

    /// <summary>Only the other half of a pair sees it, and not on somebody whose face is hidden.</summary>
    private void OnExamined(Entity<WGPsionicCharacterComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner == ent.Owner || WGCoherency.Step(Strength(args.Examiner, ent)) is not (> 0 and var step)
            || Identity.Name(ent, EntityManager) != Name(ent))
            return;

        args.PushMarkup(Loc.GetString($"wg-psionics-coherency-examine-{step}"));
    }

    private int? Character(EntityUid uid)
    {
        return TryComp<WGPsionicCharacterComponent>(uid, out var character) && character.Loaded ? character.ProfileId : null;
    }

    private Bond? Find(EntityUid one, EntityUid other)
    {
        return Character(one) is { } a && Character(other) is { } b ? _bonds.GetValueOrDefault(WGCoherency.Pair(a, b)) : null;
    }

    /// <summary>The bond between two people, begun if they have none. Null until both characters' bonds have been read.</summary>
    private Bond? Make(EntityUid one, EntityUid other)
    {
        if (Character(one) is not { } a || Character(other) is not { } b || a == b || !_present.ContainsKey(a) || !_present.ContainsKey(b))
            return null;

        return Find(one, other) ?? Add(WGCoherency.Pair(a, b), 0f);
    }

    private Bond Add((int First, int Second) pair, float strength)
    {
        var bond = new Bond { Strength = strength };
        _bonds[pair] = bond;
        _partners.GetOrNew(pair.First).Add(pair.Second);
        _partners.GetOrNew(pair.Second).Add(pair.First);
        return bond;
    }

    #endregion

    #region Kept between rounds

    private void OnLoaded(ref WGPsionicCharacterLoadedEvent args)
    {
        Read(args.Mob, args.ProfileId);
    }

    /// <summary>Reads everything a character shares with others. Until that is done nothing of theirs grows.</summary>
    private async void Read(EntityUid mob, int profile)
    {
        try
        {
            var rows = await _db.GetPsionBondsAsync(profile);
            foreach (var row in rows)
            {
                var pair = WGCoherency.Pair(row.FirstId, row.SecondId);
                // On a side server the main one may have saved a newer one since.
                if (_side.IsSide || !_bonds.ContainsKey(pair))
                    Add(pair, Math.Clamp(row.Strength, 0f, WGCoherency.Max));
            }

            if (Exists(mob))
                _present[profile] = mob;
        }
        catch (Exception e)
        {
            Log.Error($"Loading the bonds of character {profile} threw: {e}");
        }
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PostRound)
            SaveAll();
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        SaveAll();
        _present.Clear();
        _nextSave = TimeSpan.Zero;
        foreach (var bond in _bonds.Values)
        {
            bond.Earned = 0f;
            bond.Next = TimeSpan.Zero;
        }
    }

    /// <summary>Queues a write of every bond that has changed, after the last one.</summary>
    public Task SaveAll()
    {
        if (_side.IsSide || !_cfg.GetCVar(WGPsionicPersistenceCVars.Persistence))
            return Task.CompletedTask;

        var rows = _bonds.Where(b => b.Value.Unsaved)
            .Select(b => new WolfgatePsionBond { FirstId = b.Key.First, SecondId = b.Key.Second, Strength = b.Value.Strength })
            .ToList();
        if (rows.Count == 0)
            return _writes;

        foreach (var row in rows)
        {
            _bonds[(row.FirstId, row.SecondId)].Unsaved = false;
        }

        return _writes = Write(_writes, rows);
    }

    private async Task Write(Task previous, List<WolfgatePsionBond> rows)
    {
        await previous;
        try
        {
            foreach (var row in rows)
            {
                await _db.SavePsionBondAsync(row);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Writing Coherency threw: {e}");
        }
    }

    #endregion
}
