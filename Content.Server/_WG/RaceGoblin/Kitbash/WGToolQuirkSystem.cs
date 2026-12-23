using System.Linq;
using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>The oddities of kitbashed tools: a rattle, a squeak, a smell. All for show.</summary>
public sealed partial class WGToolQuirkSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGToolQuirkComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGToolQuirkComponent, SharedToolSystem.ToolDoAfterEvent>(OnToolDone);
        SubscribeLocalEvent<WGToolQuirkComponent, WGToolUsedEvent>(OnToolUsed);
    }

    /// <summary>Gives a tool a quirk at random.</summary>
    public void Give(EntityUid uid)
    {
        var quirks = _prototypes.EnumeratePrototypes<WGToolQuirkPrototype>().OrderBy(quirk => quirk.ID).ToList();
        if (quirks.Count > 0)
            EnsureComp<WGToolQuirkComponent>(uid).Quirk = _random.Pick(quirks).ID;
    }

    private void OnExamined(Entity<WGToolQuirkComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _prototypes.TryIndex(ent.Comp.Quirk, out var quirk))
            args.PushMarkup(Loc.GetString(quirk.Examine));
    }

    private void OnToolDone(Entity<WGToolQuirkComponent> ent, ref SharedToolSystem.ToolDoAfterEvent args)
    {
        if (!args.Cancelled)
            ActUp(ent, args.User);
    }

    private void OnToolUsed(Entity<WGToolQuirkComponent> ent, ref WGToolUsedEvent args)
    {
        ActUp(ent, args.User);
    }

    /// <summary>Shown and heard at the user, since a rigged tool may have just fallen to bits.</summary>
    private void ActUp(Entity<WGToolQuirkComponent> ent, EntityUid user)
    {
        if (!_prototypes.TryIndex(ent.Comp.Quirk, out var quirk) || !_random.Prob(quirk.Chance))
            return;

        _audio.PlayPvs(quirk.Sound, user);
        if (quirk.Effect is { } effect)
            SpawnAtPosition(effect, _transform.GetMoverCoordinates(user));
        if (quirk.Popup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup, ("tool", ent.Owner)), user, user);
    }
}
