using System.Diagnostics.CodeAnalysis;
using Content.Shared.DoAfter;
using Content.Shared.Tools.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceHuman.Jobs;

/// <summary>Tells which kind of job a timed action is. One that no kind lists is not a job.</summary>
public sealed partial class WGJobKindSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly Dictionary<string, WGJobKindPrototype> _kinds = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadKinds();
    }

    /// <summary>The kind of job the action is, looking inside a tool's wrapper.</summary>
    public bool TryGetKind(DoAfterArgs args, [NotNullWhen(true)] out WGJobKindPrototype? kind)
    {
        var ev = args.Event is SharedToolSystem.ToolDoAfterEvent tool ? tool.WrappedEvent : args.Event;
        return _kinds.TryGetValue(ev.GetType().Name, out kind);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGJobKindPrototype>())
            LoadKinds();
    }

    private void LoadKinds()
    {
        _kinds.Clear();
        foreach (var kind in _prototypes.EnumeratePrototypes<WGJobKindPrototype>())
        {
            foreach (var name in kind.Events)
            {
                _kinds[name] = kind;
            }
        }
    }
}
