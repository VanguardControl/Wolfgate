using System.Threading;
using System.Threading.Tasks;
using Content.Client._WG.PowderToy.Engine;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.PowderToy;

/// <summary>
/// One running game. The simulation and the drawing each have a worker, so a heavy scene slows the game down but never
/// the client, and a tick doesn't wait for the last one to be drawn.
/// </summary>
public sealed partial class PowderToySession : IDisposable
{
    public const int Width = PowderConfig.XRes;
    public const int Height = PowderConfig.YRes;

    private const float TickSeconds = 1 / 60f;

    // Ticks asked for ahead, so the worker isn't left waiting for the next client frame.
    private const int MaxTicksDue = 2;

    private readonly object _lock = new();
    private readonly Queue<Action<PowderSimulation>> _edits = new();
    private readonly List<PowderToyTimes> _listeners = new();
    private readonly PowderSimulation _shown = new();
    private readonly PowderRenderer _renderer = new();
    private Rgba32[] _front = new Rgba32[Width * Height];
    private Rgba32[] _back = new Rgba32[Width * Height];
    private Rgba32[] _taken = new Rgba32[Width * Height];
    private float _accumulator;
    private int _ticksDue;
    private int _controls;
    private int _controls2;
    private bool _drawing;
    private bool _changed;
    private bool _frameReady;
    private bool _stopping;
    private Vector2i? _lookingAt;
    private bool _lookMoved;
    private PowderToyReading? _reading;

    public bool Paused;

    /// <summary>How the simulation is shown.</summary>
    public PowderView View = PowderView.Fire;

    public int ParticleCount { get; private set; }

    /// <summary>What stopped a worker, if one crashed.</summary>
    public Exception? Error { get; private set; }

    public PowderToySession()
    {
        Task.Run(() => Guard(RunSimulation));
        Task.Run(() => Guard(RunDrawing));
    }

    /// <summary>Asks for the ticks that have come due. Those the worker can't keep up with are dropped.</summary>
    public void Update(float deltaSeconds)
    {
        if (Paused)
        {
            if (Thumbnails)
                Redraw();

            return;
        }

        _accumulator = Math.Min(_accumulator + deltaSeconds, TickSeconds * MaxTicksDue);
        while (_accumulator >= TickSeconds)
        {
            _accumulator -= TickSeconds;
            Step();
        }
    }

    /// <summary>Asks for one tick.</summary>
    public void Step()
    {
        lock (_lock)
        {
            _ticksDue = Math.Min(_ticksDue + 1, MaxTicksDue);
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>Changes the simulation between ticks, on its worker.</summary>
    public void Edit(Action<PowderSimulation> edit)
    {
        lock (_lock)
        {
            _edits.Enqueue(edit);
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>Repeats an edit at every pixel from one point to another.</summary>
    public void Stroke(Vector2i from, Vector2i to, Action<PowderSimulation, int, int> stamp)
    {
        Edit(sim =>
        {
            foreach (var point in PowderLines.Between(new Vec2i(from.X, from.Y), new Vec2i(to.X, to.Y)))
            {
                stamp(sim, point.X, point.Y);
            }
        });
    }

    /// <summary>Sets what both stickmen are told to do: 1 left, 2 right, 4 up, 8 down.</summary>
    public void SetControls(int player, int player2)
    {
        lock (_lock)
        {
            _controls = player;
            _controls2 = player2;
        }
    }

    /// <summary>Draws the present state again, as after a change of view while paused.</summary>
    public void Redraw()
    {
        lock (_lock)
        {
            // An edit that is already waiting ends in a new picture anyway.
            if (_edits.Count > 0)
                return;

            _edits.Enqueue(_ => { });
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>Sets the pixel that <see cref="Reading"/> describes, or none.</summary>
    public void LookAt(Vector2i? pixel)
    {
        lock (_lock)
        {
            if (_lookingAt == pixel)
                return;

            _lookingAt = pixel;
            _lookMoved = true;
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>What is at the pixel being looked at.</summary>
    public PowderToyReading? Reading
    {
        get
        {
            lock (_lock)
            {
                return _reading;
            }
        }
    }

    /// <summary>The newest frame, if one finished since the last call. It stays as it is until the next call.</summary>
    public bool TryTakeFrame(out Rgba32[] pixels)
    {
        lock (_lock)
        {
            if (_frameReady)
                (_front, _taken) = (_taken, _front);

            pixels = _taken;
            var ready = _frameReady;
            _frameReady = false;
            return ready;
        }
    }

    /// <summary>Starts recording times for one reader. Each reader has its own, so none takes another's.</summary>
    public PowderToyTimes Listen()
    {
        var times = new PowderToyTimes();
        lock (_lock)
        {
            _listeners.Add(times);
        }

        return times;
    }

    /// <summary>Milliseconds that each tick and each drawing took since this reader's last call.</summary>
    public void TakeTimes(PowderToyTimes times, List<float> ticks, List<float> draws)
    {
        lock (_lock)
        {
            ticks.AddRange(times.Ticks);
            draws.AddRange(times.Draws);
            times.Ticks.Clear();
            times.Draws.Clear();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _stopping = true;
            Monitor.PulseAll(_lock);
        }
    }

    private void Guard(Action run)
    {
        try
        {
            run();
        }
        catch (Exception e)
        {
            lock (_lock)
            {
                Error ??= e;
                _stopping = true;
                Monitor.PulseAll(_lock);
            }
        }
    }

    private void RunSimulation()
    {
        var sim = new PowderSimulation();
        var edits = new List<Action<PowderSimulation>>();
        var stopwatch = new Stopwatch();

        while (true)
        {
            bool tick;
            bool draw;
            Vector2i? lookingAt;
            lock (_lock)
            {
                while (!_stopping && _ticksDue == 0 && _edits.Count == 0 && !_lookMoved && (!_changed || _drawing))
                {
                    Monitor.Wait(_lock);
                }

                if (_stopping)
                    return;

                tick = _ticksDue > 0;
                if (tick)
                    _ticksDue--;

                edits.AddRange(_edits);
                _edits.Clear();
                sim.Player.Comm = _controls;
                sim.Player2.Comm = _controls2;
                lookingAt = _lookingAt;
                _lookMoved = false;
            }

            foreach (var edit in edits)
            {
                edit(sim);
            }

            if (tick)
            {
                stopwatch.Restart();
                sim.Tick();
                var time = (float) stopwatch.Elapsed.TotalMilliseconds;
                lock (_lock)
                {
                    foreach (var listener in _listeners)
                    {
                        listener.Ticks.Add(time);
                    }
                }
            }

            PowderToyReading? reading = lookingAt is { } pixel ? Read(sim, pixel) : null;
            lock (_lock)
            {
                _reading = reading;
                ParticleCount = sim.ParticleCount;
                _changed |= tick || edits.Count > 0;
                draw = _changed && !_drawing;
            }

            edits.Clear();
            if (!draw)
                continue;

            // The other worker is waiting, so nothing reads this while it is filled.
            _shown.CopyForDrawing(sim);
            lock (_lock)
            {
                _changed = false;
                _drawing = true;
                Monitor.PulseAll(_lock);
            }
        }
    }

    private void RunDrawing()
    {
        var stopwatch = new Stopwatch();
        while (true)
        {
            lock (_lock)
            {
                while (!_stopping && !_drawing)
                {
                    Monitor.Wait(_lock);
                }

                if (_stopping)
                    return;
            }

            stopwatch.Restart();
            _renderer.View = View;
            _renderer.Render(_shown);
            Array.Copy(_renderer.Pixels, _back, _back.Length);
            var time = (float) stopwatch.Elapsed.TotalMilliseconds;

            lock (_lock)
            {
                (_front, _back) = (_back, _front);
                _frameReady = true;
                foreach (var listener in _listeners)
                {
                    listener.Draws.Add(time);
                }
            }

            if (Thumbnails)
                DrawThumbnail(_shown);

            lock (_lock)
            {
                _drawing = false;
                Monitor.PulseAll(_lock);
            }
        }
    }

    private static PowderToyReading Read(PowderSimulation sim, Vector2i pixel)
    {
        var at = pixel.Y * Width + pixel.X;
        var cell = pixel.Y / PowderConfig.Cell * PowderConfig.XCells + pixel.X / PowderConfig.Cell;
        var entry = sim.Photons[at] != 0 ? sim.Photons[at] : sim.Map[at];
        var wall = sim.Walls[cell];
        var pressure = sim.Air.Pressure[cell];
        if (entry == 0)
            return new PowderToyReading(Pt.NONE, 0, wall, 0, pressure);

        var part = sim.Parts[PowderConfig.Id(entry)];
        return new PowderToyReading(part.Type, part.Ctype, wall, part.Temp, pressure);
    }
}

/// <summary>What is at one pixel: a particle's type, ctype and temperature in kelvin, the wall there and the pressure.</summary>
public readonly record struct PowderToyReading(int Type, int Ctype, byte Wall, float Temperature, float Pressure);

/// <summary>Times that one reader hasn't taken yet.</summary>
public sealed class PowderToyTimes
{
    public readonly List<float> Ticks = new();
    public readonly List<float> Draws = new();
}
