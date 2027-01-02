using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.DoAfter;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>Prisoners who gave in. They sit in the pews like the rest, but can be shaken awake and taken home.</summary>
public sealed partial class WGCathedralPewSystem
{
    /// <summary>Lines they have for it in <c>nave.ftl</c>.</summary>
    private const int WokenLines = 4;

    private static readonly TimeSpan ShakeTime = TimeSpan.FromSeconds(10);

    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private void Shake(Entity<WGSeatedComponent> ent, EntityUid user)
    {
        var args = new DoAfterArgs(EntityManager, user, ShakeTime, new WGPewShakeDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        if (_doAfter.TryStartDoAfter(args))
            _popup.PopupEntity(Loc.GetString("wg-cathedral-pew-shake"), ent, user);
    }

    /// <summary>They get up, by the name on their plate, and go with whoever woke them.</summary>
    private void OnShaken(Entity<WGSeatedComponent> ent, ref WGPewShakeDoAfterEvent args)
    {
        var seat = ent.Comp.Seat;
        if (args.Cancelled || args.Handled || !TryGet(out var nave) || !_table.TryGetTable(out var ground) || !TryComp<WGCathedralPewComponent>(seat, out var pew)
            || pew.Sitter is not { Kind: WGPewKind.Taken, Standing: null, Down: false } sitter)
            return;

        args.Handled = true;
        Clear(nave.Value, (seat, pew));
        var body = _table.MakePilgrim(ground.Value, sitter.Name.Length, Transform(seat).Coordinates, number: CompOrNull<WGFolkComponent>(seat)?.Number);
        Up(seat, body, WGFolkAs.Body);
        _meta.SetEntityName(body, sitter.Name);
        _faces.Count(args.User, WGFaceTally.Pew);
        _dissenters.Free(body, args.User, Loc.GetString($"wg-cathedral-pew-woken-{_random.Next(WokenLines) + 1}"));
        Log.Info($"{ToPrettyString(args.User)} woke {ToPrettyString(body)}.");
    }
}
