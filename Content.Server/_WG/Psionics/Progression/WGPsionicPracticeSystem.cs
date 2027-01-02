using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.SideServer;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// A power somebody has just learned burns until it is trained. Each use puts a grade of resonance burn on them, short of
/// harm, and one use in every couple of minutes teaches them something. On a side server neither happens.
/// </summary>
public sealed partial class WGPsionicPracticeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGSideServerManager _side = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPowerUsed);
    }

    /// <summary>Marks every power a psion has now and didn't have before as new to them.</summary>
    public void Learn(Entity<WGPsionComponent> ent, IReadOnlyCollection<ProtoId<WGPsionicPowerPrototype>> before, bool tell = true)
    {
        var uses = Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.PracticeUses), 0, WGPsionicPractice.Most);
        if (uses == 0 || _side.IsSide)
            return;

        var names = new List<string>();
        foreach (var id in ent.Comp.Powers)
        {
            if (before.Contains(id) || !_proto.TryIndex(id, out var power) || !WGPsionicPractice.Applies(power, _proto))
                continue;

            ent.Comp.Practice[id] = uses;
            names.Add(Loc.GetString(power.Name));
        }

        if (names.Count == 0)
            return;

        ent.Comp.Unsaved = true;
        Dirty(ent);
        if (tell)
            _chat.Private(ent, Loc.GetString("wg-psionics-practice-new", ("powers", string.Join(", ", names))));
    }

    /// <summary>Drops the training of powers a psion no longer has. Learned again, they are new again.</summary>
    public void Forget(Entity<WGPsionComponent> ent)
    {
        foreach (var id in ent.Comp.Practice.Keys.ToList())
        {
            if (!ent.Comp.Powers.Contains(id))
                ent.Comp.Practice.Remove(id);
        }

        Dirty(ent);
    }

    private void OnPowerUsed(ref WGPsionicPowerUsedEvent args)
    {
        // Whoever borrowed for it has already paid worse, and learned nothing.
        if (_side.IsSide || args.Cost <= 0 || args.Borrowed > 0 || !TryComp<WGPsionComponent>(args.Psion, out var psion)
            || !psion.Practice.TryGetValue(args.Power.ID, out var left))
            return;

        var burn = Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.PracticeBurn), 0, 2);
        if (psion.Strain < burn)
            _psionics.Burn((args.Psion, psion), 1);

        var now = _timing.CurTime;
        if (psion.PracticeNext.TryGetValue(args.Power.ID, out var next) && now < next)
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-practice-soon"), args.Psion, args.Psion, PopupType.SmallCaution);
            return;
        }

        psion.PracticeNext[args.Power.ID] = now + TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.PracticeRest)));
        psion.Unsaved = true;
        if (--left > 0)
        {
            psion.Practice[args.Power.ID] = left;
            _popup.PopupEntity(Loc.GetString("wg-psionics-practice-burn", ("left", left)), args.Psion, args.Psion, PopupType.SmallCaution);
            return;
        }

        psion.Practice.Remove(args.Power.ID);
        psion.PracticeNext.Remove(args.Power.ID);
        _popup.PopupEntity(Loc.GetString("wg-psionics-practice-done"), args.Psion, args.Psion, PopupType.Medium);
    }
}
