using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Strain;

/// <summary>
/// Colour bleed on an Esper's own screen: cracks of colour that reach further in with each grade of resonance burn, and
/// draw back as it eases. Burnt out, they are grey. Nobody else sees them.
/// </summary>
public sealed partial class WGPsionicBleedOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _cache = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicBleed";
    private const string Path = "/Textures/_WG/Psionics/Strain/";
    private static readonly string[] Pictures = { "hairline.png", "fracture.png", "critical.png" };

    /// <summary>How strongly each grade shows once it has settled, and just as it opens.</summary>
    private static readonly float[] Settled = { 0.5f, 0.6f, 0.7f };
    private const float Opening = 0.95f;

    /// <summary>Seconds for one grade to give way to the next, and for a new one to settle.</summary>
    private const float Turn = 1.6f;
    private const float Settle = 3f;

    private readonly ShaderInstance[] _shaders = new ShaderInstance[Pictures.Length];
    private readonly Texture?[] _cracks = new Texture?[Pictures.Length];
    private readonly float[] _shown = new float[Pictures.Length];
    private int _grade;
    private float _flare;
    private float _ash;

    /// <summary>True with reduced motion: the cracks don't breathe or flare.</summary>
    public bool Still;

    /// <summary>False when the player has turned them off.</summary>
    public bool Wanted = true;

    /// <summary>The grade on show now, 0 for none.</summary>
    public int Grade => _grade;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGPsionicBleedOverlay()
    {
        IoCManager.InjectDependencies(this);
        for (var i = 0; i < _shaders.Length; i++)
        {
            _shaders[i] = _proto.Index(Shader).InstanceUnique();
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        var psion = Wanted && _entMan.TryGetComponent(_player.LocalEntity, out WGPsionComponent? comp) ? comp : null;
        var burnt = psion?.BurnoutRemaining > 0f;
        var grade = psion == null ? 0 : burnt ? WGPsionComponent.MaxStrain : Math.Clamp(psion.Strain, 0, Pictures.Length);
        if (grade > _grade)
            _flare = 1f;

        _grade = grade;
        _flare = Math.Max(0f, _flare - args.DeltaSeconds / Settle);
        _ash = Step(_ash, burnt ? 1f : 0f, args.DeltaSeconds / Turn);
        for (var i = 0; i < _shown.Length; i++)
        {
            _shown[i] = Step(_shown[i], i == grade - 1 ? 1f : 0f, args.DeltaSeconds / Turn);
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!_entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) || args.Viewport.Eye != eye.Eye)
            return false;

        foreach (var shown in _shown)
        {
            if (shown > 0f)
                return true;
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.ScreenHandle;
        for (var i = 0; i < _shown.Length; i++)
        {
            if (_shown[i] <= 0f)
                continue;

            var crack = _cracks[i] ??= _cache.GetResource<TextureResource>(Path + Pictures[i]).Texture;
            var strength = MathHelper.Lerp(Settled[i], Opening, Still ? 0f : _flare * _flare);
            _shaders[i].SetParameter("strength", _shown[i] * strength);
            _shaders[i].SetParameter("ash", _ash);
            _shaders[i].SetParameter("still", Still);
            handle.UseShader(_shaders[i]);
            handle.DrawTextureRectRegion(crack, args.ViewportBounds, Fill(crack.Size, args.ViewportBounds.Size));
        }

        handle.UseShader(null);
    }

    /// <summary>The part of a picture that fills a view of this size without being stretched, from its middle.</summary>
    public static UIBox2 Fill(Vector2i picture, Vector2i view)
    {
        var scale = Math.Max(view.X / (float) picture.X, view.Y / (float) picture.Y);
        var size = new System.Numerics.Vector2(view.X, view.Y) / scale;
        var corner = (new System.Numerics.Vector2(picture.X, picture.Y) - size) / 2f;
        return UIBox2.FromDimensions(corner, size);
    }

    private static float Step(float from, float to, float by)
    {
        return from < to ? Math.Min(to, from + by) : Math.Max(to, from - by);
    }
}
