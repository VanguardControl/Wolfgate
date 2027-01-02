using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;

namespace Content.Server._WG.Cathedral.Nave;

/// <summary>What a noise does in the nave. Whoever sits near it opens their eyes and looks, and with too much of it some of them stand up.</summary>
public sealed partial class WGCathedralPrecentorSystem
{
    /// <summary>Tiles from somebody who runs within which they are heard, and for how many seconds more they are looked at.</summary>
    private const float Runs = 3f, RunsFor = 3f;

    /// <summary>Seconds of being looked at for each point of suspicion that a noise is worth.</summary>
    private const float LooksFor = 0.3f;

    /// <summary>The noise that has them stand up: three shots, or a blast. What is left of it after a second, and seconds between two counts.</summary>
    private const float Enough = 3f, Settles = 0.95f, Listens = 0.5f;

    private void InitializeWoken()
    {
        SubscribeLocalEvent<WGCathedralHeardEvent>(OnHeard);
        SubscribeLocalEvent<WGCathedralNoiseEvent>(OnNoise);
    }

    private void OnHeard(ref WGCathedralHeardEvent args)
    {
        if (TryComp<WGNaveVisitorComponent>(args.Mob, out var visitor))
            Open((args.Mob, visitor), args.Reach, args.Amount * LooksFor);
    }

    private void OnNoise(ref WGCathedralNoiseEvent args)
    {
        if (!TryGet(out var nave, out var precentor) || nave.Owner != args.Ground || precentor.Comp.Verse != WGVerse.Conducting
            || !TryComp<WGCathedralLayerComponent>(nave, out var layer) || !WGCathedralNave.Contains(args.At - layer.Centre))
            return;

        nave.Comp.Noise += args.Amount;
        if (nave.Comp.Noise < Enough)
            return;

        nave.Comp.Noise = 0f;
        Begin(nave, precentor);
    }

    /// <summary>Lets the noise die away, has whoever runs be heard, and tells whoever it waits for that it does.</summary>
    private void Listen(Entity<WGCathedralNaveComponent> nave, WGPrecentorComponent precentor, TimeSpan now)
    {
        if (now < nave.Comp.NextListen)
            return;

        nave.Comp.NextListen = now + TimeSpan.FromSeconds(Listens);
        nave.Comp.Noise *= MathF.Pow(Settles, Listens);
        var here = EntityQueryEnumerator<WGNaveVisitorComponent, WGCathedralVisitorComponent>();
        while (here.MoveNext(out var uid, out var visitor, out var known))
        {
            if ((known.Conduct & WGConduct.Runs) != 0 && !known.Quiet)
                Open((uid, visitor), Runs, RunsFor);

            Cue(precentor, (uid, visitor), now);
        }
    }

    /// <summary>Has those near a visitor look at them for a while. What was louder counts until it is over.</summary>
    private void Open(Entity<WGNaveVisitorComponent> visitor, float reach, float seconds)
    {
        var now = _timing.CurTime;
        var until = now + TimeSpan.FromSeconds(seconds);
        if (now < visitor.Comp.Until && (visitor.Comp.Loud > reach || visitor.Comp.Loud == reach && until < visitor.Comp.Until + TimeSpan.FromSeconds(1)))
            return;

        (visitor.Comp.Loud, visitor.Comp.Until) = (reach, until);
        Dirty(visitor);
    }
}
