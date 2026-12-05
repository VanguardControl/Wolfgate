using Content.Shared.Tag;

namespace Content.Server._WG.Traits;

/// <summary>Tracks the silk-crafting access granted by the Bionic Spinarette trait or augment.</summary>
public sealed partial class WGBionicSpinaretteSystem : EntitySystem
{
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBionicSpinaretteComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGBionicSpinaretteComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGBionicSpinaretteComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.AddedSpiderCraftTag = _tags.AddTag(ent, "SpiderCraft");
    }

    private void OnShutdown(Entity<WGBionicSpinaretteComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.AddedSpiderCraftTag)
            _tags.RemoveTag(ent, "SpiderCraft");
    }
}

[RegisterComponent, Access(typeof(WGBionicSpinaretteSystem))]
public sealed partial class WGBionicSpinaretteComponent : Component
{
    /// <summary>Whether this component added the tag, so removal preserves pre-existing crafting access.</summary>
    public bool AddedSpiderCraftTag;
}
