using System.Linq;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Mobs;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>Those in the pews who stand up for the Precentor, and how they get back to their seats.</summary>
public sealed partial class WGCathedralPrecentorSystem
{
    /// <summary>One in this many of those in the pews stand up as a verse begins, how many at most, and how many are ever up together.</summary>
    private const int OneIn = 6, MostAtOnce = 20, MostUp = 30;

    /// <summary>Tiles from their seat at which they sit down in it.</summary>
    private const float AtSeat = 1.1f;

    private static readonly Robust.Shared.Prototypes.EntProtoId Risen = "WGMobCongregant";

    /// <summary>How long they walk back for, before they are simply there, how long they remember whom they were told of, and how often they are told.</summary>
    private static readonly TimeSpan WalkFor = TimeSpan.FromSeconds(20), Remember = TimeSpan.FromSeconds(60), Tells = TimeSpan.FromSeconds(3);

    private readonly List<Entity<WGRisenComponent>> _up = new();

    /// <summary>How many stand up as a verse begins, with the pews as full as they are.</summary>
    public static int AtOnce(int sitting)
    {
        return Math.Min((int) MathF.Ceiling(sitting / (float) OneIn), MostAtOnce);
    }

    private static int AtOnce(WGCathedralNaveComponent nave) => AtOnce(nave.Count);

    /// <summary>Has so many of those in the pews stand up, from every side that is still led. Bodies and candles don't.</summary>
    private void Rouse(Entity<WGCathedralNaveComponent> nave, int count)
    {
        var silent = CompOrNull<WGPrecentorComponent>(nave.Comp.Precentor);
        // In the last verse there is nobody to lead either side, and it is all one.
        var led = silent is { Verse: WGVerse.Second };
        var asleep = nave.Comp.Seats.Where(seat => CompOrNull<WGCathedralPewComponent>(seat) is { Sitter: { Standing: null, Down: false } sitter } pew
                                                   && sitter.Kind is WGPewKind.Old or WGPewKind.Taken && !(led && silent!.Gone(pew.Left))).ToList();
        _random.Shuffle(asleep);
        foreach (var seat in asleep.Take(Math.Clamp(MostUp - Up(), 0, count)))
        {
            var pew = Comp<WGCathedralPewComponent>(seat);
            _pews.Hide(pew);
            var uid = SpawnAttachedTo(Risen, Transform(seat).Coordinates);
            var risen = EnsureComp<WGRisenComponent>(uid);
            risen.Seat = seat;
            risen.Left = pew.Left;
            pew.Sitter!.Standing = uid;
            _pews.Up(seat, uid, WGFolkAs.Drawn);
        }
    }

    /// <summary>Tells those who are up where everybody in the nave is, over and over. Nobody sees from the back rows to the choir, and in the tick they rise they have no senses yet.</summary>
    private void Lead(TimeSpan now)
    {
        foreach (var risen in AllUp())
        {
            if (now < risen.Comp.NextTold || risen.Comp.SitsBy != null || !HasComp<MobSensesComponent>(risen) || !_mobs.IsAlive(risen))
                continue;

            risen.Comp.NextTold = now + Tells;
            Point(risen, now);
        }
    }

    /// <summary>Tells one of them of everybody in the nave.</summary>
    private void Point(EntityUid risen, TimeSpan now)
    {
        var here = EntityQueryEnumerator<WGNaveVisitorComponent, TransformComponent>();
        while (here.MoveNext(out var mob, out _, out var xform))
        {
            if (_mobs.IsAlive(mob))
                _senses.Report(risen, mob, xform.Coordinates, now, now + Remember, alert: true);
        }
    }

    private int Up()
    {
        var up = 0;
        var all = EntityQueryEnumerator<WGRisenComponent>();
        while (all.MoveNext(out var uid, out _))
        {
            if (_mobs.IsAlive(uid))
                up++;
        }

        return up;
    }

    private List<Entity<WGRisenComponent>> AllUp()
    {
        _up.Clear();
        var all = EntityQueryEnumerator<WGRisenComponent>();
        while (all.MoveNext(out var uid, out var comp))
        {
            _up.Add((uid, comp));
        }

        return _up;
    }

    /// <summary>Those of one side, or of both, let their arms fall, turn round and walk back to where they sat, whatever goes on round them.</summary>
    private void SendBack(bool? left)
    {
        foreach (var risen in AllUp())
        {
            if (left is { } side && risen.Comp.Left != side || risen.Comp.SitsBy != null || !_mobs.IsAlive(risen))
                continue;

            if (TerminatingOrDeleted(risen.Comp.Seat))
            {
                Sit(risen);
                continue;
            }

            risen.Comp.SitsBy = _timing.CurTime + WalkFor;
            if (TryComp<HTNComponent>(risen, out var htn))
                _htn.SetHTNEnabled((risen, htn), false);

            _steering.Register(risen, Transform(risen.Comp.Seat).Coordinates);
        }
    }

    private void WalkBack(TimeSpan now)
    {
        foreach (var risen in AllUp())
        {
            if (risen.Comp.SitsBy is not { } by || !_mobs.IsAlive(risen))
                continue;

            if (now >= by || TerminatingOrDeleted(risen.Comp.Seat) || (_transform.GetWorldPosition(risen) - _transform.GetWorldPosition(risen.Comp.Seat)).Length() < AtSeat)
                Sit(risen);
        }
    }

    /// <summary>One of them sits down again, whole.</summary>
    private void Sit(Entity<WGRisenComponent> risen)
    {
        if (TryComp<WGCathedralPewComponent>(risen.Comp.Seat, out var pew) && pew.Sitter is { } sitter && sitter.Standing == risen.Owner)
        {
            sitter.Standing = null;
            sitter.Down = false;
            _pews.Show((risen.Comp.Seat, pew));
        }

        RemComp<WGRisenComponent>(risen);
        QueueDel(risen);
    }

    /// <summary>Everybody is back in their seat, and those who were killed never were.</summary>
    private void SeatAll(Entity<WGCathedralNaveComponent> nave)
    {
        foreach (var risen in AllUp())
        {
            Sit(risen);
        }

        foreach (var seat in nave.Comp.Seats)
        {
            if (!TryComp<WGCathedralPewComponent>(seat, out var pew) || pew.Sitter is not { } sitter)
                continue;

            sitter.Down = false;
            sitter.Standing = null;
            _pews.Show((seat, pew));
        }

        _pews.Count(nave);
    }

    /// <summary>Killing one of them empties the seat, for as long as it lasts.</summary>
    private void OnRisenState(Entity<WGRisenComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive || !TryComp<WGCathedralPewComponent>(ent.Comp.Seat, out var pew) || pew.Sitter is not { } sitter
            || !_pews.TryGet(out var nave))
            return;

        sitter.Down = true;
        // As it is sung they are back in it.
        _pews.Away(ent.Comp.Seat, false);
        _pews.Count(nave.Value);
    }
}
