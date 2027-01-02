using Content.Client._WG.Psionics.Tell;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>
/// Plays the Kinesis powers on the bodies they touch. The server says when each moment lands; a Grip or a Lift then
/// stays for as long as its component does.
/// </summary>
public sealed partial class WGPsionicKinesisMomentSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGPsionicTellSystem _tell = default!;

    /// <summary>How long a loop goes on after its hold is gone, for the moment that ends it to arrive.</summary>
    private const float Grace = 0.25f;
    private const float Volume = -5f;

    private readonly Dictionary<EntityUid, WGPsionicKinesisPlaying> _playing = new();
    private readonly List<EntityUid> _over = new();
    private readonly List<(EntityUid Uid, float Volume)> _voices = new();
    private WGPsionicKinesisMomentOverlay _overlay = default!;

    /// <summary>With reduced motion each power is one held picture.</summary>
    public bool Still { get; private set; }

    /// <summary>What is running, and on whom.</summary>
    public IReadOnlyDictionary<EntityUid, WGPsionicKinesisPlaying> Playing => _playing;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicKinesisMomentEvent>(OnMoment);
        _overlay = new WGPsionicKinesisMomentOverlay(EntityManager, _proto, this);
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => Still = still, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnMoment(WGPsionicKinesisMomentEvent ev)
    {
        // The message reaches further than the view, and a body that left it can hold no sound.
        if (!TryGetEntity(ev.On, out var on) || (MetaData(on.Value).Flags & MetaDataFlags.Detached) != 0)
            return;

        if (!ev.Quiet)
            Sound(on.Value, ev.Moment, ev.Step);

        if (WGPsionicKinesisClip.For(ev.Moment, ev.Step) is not { } clip)
            return;

        _playing[on.Value] = new WGPsionicKinesisPlaying
        {
            Moment = ev.Moment,
            Clip = clip,
            Colour = ev.Colour,
            Way = ev.Way,
            Hand = ev.Hand,
        };
    }

    /// <summary>One frame of a clip, as its coloured sheet and its core.</summary>
    public (Texture Colour, Texture Core) Frame(WGPsionicKinesisPlaying playing)
    {
        var colour = Frames(playing.Clip, "-c1");
        var core = Frames(playing.Clip, "-core");
        var at = Still ? playing.Clip.Still : (int) (playing.Time * WGPsionicKinesisClip.FrameRate);
        at = playing.Clip.Loops && !Still ? at % colour.Length : Math.Clamp(at, 0, colour.Length - 1);
        return (colour[at], core[Math.Min(at, core.Length - 1)]);
    }

    public float Length(WGPsionicKinesisClip clip)
    {
        return Frames(clip, "-c1").Length / WGPsionicKinesisClip.FrameRate;
    }

    private Texture[] Frames(WGPsionicKinesisClip clip, string layer)
    {
        var rsi = new SpriteSpecifier.Rsi(WGPsionicKinesisClip.Folder / $"{clip.Sheet}.rsi", clip.State + layer);
        return _sprite.GetState(rsi).GetFrames(RsiDirection.South);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _over.Clear();
        foreach (var (uid, playing) in _playing)
        {
            if (TerminatingOrDeleted(uid) || !Advance(uid, playing, frameTime))
                _over.Add(uid);
        }

        foreach (var uid in _over)
        {
            _playing.Remove(uid);
        }

        // Whoever comes into view already held starts in the middle of it.
        var gripped = EntityQueryEnumerator<WGPsionicGrippedComponent>();
        while (gripped.MoveNext(out var uid, out var grip))
        {
            Hold(uid, WGPsionicKinesisMoment.Grip, WGPsionicKinesisClip.Gripped, grip.Colour);
        }

        var lifted = EntityQueryEnumerator<WGPsionicLiftedComponent>();
        while (lifted.MoveNext(out var uid, out var lift))
        {
            Hold(uid, WGPsionicKinesisMoment.Lift, WGPsionicKinesisClip.Lifted, lift.Colour);
        }

        Voices();
    }

    private void Hold(EntityUid uid, WGPsionicKinesisMoment moment, WGPsionicKinesisClip clip, Color colour)
    {
        if (!_playing.ContainsKey(uid))
            _playing[uid] = new WGPsionicKinesisPlaying { Moment = moment, Clip = clip, Colour = colour };
    }

    /// <summary>Moves an animation on. False when there is nothing left of it.</summary>
    private bool Advance(EntityUid uid, WGPsionicKinesisPlaying playing, float frameTime)
    {
        playing.Time += frameTime;
        if (playing.Clip.Loops)
        {
            var held = playing.Moment == WGPsionicKinesisMoment.Lift
                ? HasComp<WGPsionicLiftedComponent>(uid)
                : HasComp<WGPsionicGrippedComponent>(uid);
            playing.Unheld = held ? 0f : playing.Unheld + frameTime;
            return playing.Unheld < Grace;
        }

        var length = Length(playing.Clip);
        if (playing.Time < length + playing.Clip.Linger)
            return true;

        if (playing.Clip.Next is not { } next)
            return false;

        playing.Time -= length;
        playing.Clip = next;
        return true;
    }

    private void Sound(EntityUid on, WGPsionicKinesisMoment moment, int step)
    {
        // Each beat of a Crush is a little lower and nearer than the last.
        var beat = Math.Clamp(step - 1, 0, 7);
        var (name, gain, pitch) = moment switch
        {
            WGPsionicKinesisMoment.Grip => ("grip", 1f, 1f),
            WGPsionicKinesisMoment.Manifest => ("manifest", 1f, 1f),
            WGPsionicKinesisMoment.Pull => ("pull", 1f, 1f),
            WGPsionicKinesisMoment.Wrest => ("wrest", 1f, 1f),
            WGPsionicKinesisMoment.Lift => ("lift", 1f, 1f),
            WGPsionicKinesisMoment.Slam => ("slam", 1f, 1f),
            WGPsionicKinesisMoment.Throw => ("throw", 1f, 1f),
            WGPsionicKinesisMoment.Crush when step == 0 => ("crush", 1f, 1f),
            WGPsionicKinesisMoment.Crush or WGPsionicKinesisMoment.CrushLast => ("pressure", 0.51f + 0.064f * beat, 1.1f - 0.036f * beat),
            WGPsionicKinesisMoment.GripEnd or WGPsionicKinesisMoment.LiftEnd => ("release", 0.72f, 1f),
            WGPsionicKinesisMoment.CrushEnd => ("release", 0.65f, 0.85f),
            _ => (string.Empty, 0f, 1f),
        };
        if (name.Length == 0)
            return;

        var volume = Volume + SharedAudioSystem.GainToVolume(gain);
        var sound = new SoundPathSpecifier($"/Audio/_WG/Psionics/Kinesis/{name}.ogg");
        if (_audio.PlayEntity(sound, Filter.Local(), on, false, AudioParams.Default.WithVolume(volume).WithPitchScale(pitch)) is { } voice)
            _voices.Add((voice.Entity, volume));
    }

    /// <summary>
    /// A power cuts a hole in everything its witnesses hear, and its own voice is what is left in it: that is turned up
    /// by as much as the rest is turned down. A capstone's silence is whole, and stays whole.
    /// </summary>
    private void Voices()
    {
        var left = _tell.Left;
        for (var i = _voices.Count - 1; i >= 0; i--)
        {
            var (uid, volume) = _voices[i];
            if (TerminatingOrDeleted(uid))
            {
                _voices.RemoveSwap(i);
                continue;
            }

            var raised = left is > 0f and < 1f ? MathF.Min(0f, volume - SharedAudioSystem.GainToVolume(left)) : volume;
            _audio.SetVolume(uid, raised);
        }
    }
}
