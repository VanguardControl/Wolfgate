using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Modsuits.Systems;

/// <summary>Why <see cref="ModSuitSystem.TryReplate"/> refused.</summary>
public enum ModReplateRefusal : byte
{
    None,
    UnknownPattern,
    NotInactive,
    Busy,
    PartsOut,
}

public sealed partial class ModSuitSystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    /// Swaps the suit's theme, parts and inbuilt modules for a pattern's. The suit must be off with every part
    /// retracted. Removable modules the new theme forbids or can't fit leave newest first, never storage modules,
    /// into the suit's storage or next to the suit.
    /// </summary>
    public bool TryReplate(Entity<ModSuitComponent> ent,
        ProtoId<ModPatternPrototype> patternId,
        out ModReplateRefusal refusal,
        List<EntityUid>? removed = null)
    {
        refusal = CanReplate(ent, patternId);
        if (refusal != ModReplateRefusal.None)
            return false;

        var pattern = _proto.Index(patternId);

        foreach (var part in ent.Comp.PartEntities.Values.ToArray())
        {
            EmptyPart(ent, part);
            Del(part);
        }
        ent.Comp.PartEntities.Clear();

        foreach (var module in ent.Comp.ModulesContainer.ContainedEntities.ToArray())
        {
            if (!TryComp<ModModuleComponent>(module, out var moduleComp) || moduleComp.Removable)
                continue;

            DetachModule(ent, (module, moduleComp));
            Del(module);
        }

        ent.Comp.Theme = pattern.Theme;
        ent.Comp.Parts = new Dictionary<string, EntProtoId>(pattern.Parts);
        ent.Comp.InbuiltModules = new List<EntProtoId>(pattern.InbuiltModules);
        ent.Comp.Pattern = patternId;

        SpawnParts(ent);
        SpawnInbuiltModules(ent);
        ShedModules(ent, removed);

        var replaced = new ModPartsReplacedEvent(ent);
        foreach (var module in ent.Comp.ModulesContainer.ContainedEntities.ToArray())
        {
            RaiseLocalEvent(module, ref replaced);
        }

        RefreshDrain(ent);
        Dirty(ent);
        RaiseUpdated(ent);
        return true;
    }

    /// <summary>The parts currently worn.</summary>
    public IEnumerable<EntityUid> GetDeployedParts(Entity<ModSuitComponent> ent)
    {
        foreach (var (slot, part) in ent.Comp.PartEntities)
        {
            if (IsPartDeployed(ent, slot))
                yield return part;
        }
    }

    /// <summary>Retracts every part at once, whatever the suit is doing, and stops any still deploying; true if any were out.</summary>
    public bool RetractAll(Entity<ModSuitComponent> ent)
    {
        if (ent.Comp.DeployQueue.Count > 0)
        {
            ent.Comp.DeployQueue.Clear();
            Dirty(ent);
        }

        CancelSeal(ent);
        var any = false;
        foreach (var slot in ent.Comp.PartEntities.Keys.ToArray())
        {
            any |= TryRetractPart(ent, slot, null, force: true, silent: true);
        }

        return any;
    }

    /// <summary>Checks <see cref="TryReplate"/>'s refusals without changing anything.</summary>
    public ModReplateRefusal CanReplate(Entity<ModSuitComponent> ent, ProtoId<ModPatternPrototype> patternId)
    {
        if (!_proto.HasIndex(patternId))
            return ModReplateRefusal.UnknownPattern;

        if (ent.Comp.State != ModSuitState.Inactive)
            return ModReplateRefusal.NotInactive;

        if (ent.Comp.DeployQueue.Count > 0 || ent.Comp.ActivationQueue.Count > 0)
            return ModReplateRefusal.Busy;

        foreach (var part in ent.Comp.PartEntities.Values)
        {
            if (!ent.Comp.PartsContainer.Contains(part))
                return ModReplateRefusal.PartsOut;
        }

        return ModReplateRefusal.None;
    }

    /// <summary>
    /// Removes removable modules the current theme forbids or its inbuilt modules exclude, then the newest ones until
    /// complexity fits.
    /// </summary>
    private void ShedModules(Entity<ModSuitComponent> ent, List<EntityUid>? removed)
    {
        var theme = _proto.Index(ent.Comp.Theme);
        var removable = new List<Entity<ModModuleComponent>>();
        foreach (var module in ent.Comp.ModulesContainer.ContainedEntities)
        {
            if (TryComp<ModModuleComponent>(module, out var comp)
                && comp.Removable
                && !HasComp<ModStorageModuleComponent>(module))
                removable.Add((module, comp));
        }

        var shed = new List<Entity<ModModuleComponent>>();
        foreach (var module in removable)
        {
            if (_whitelist.IsWhitelistFail(theme.AllowedModules, module)
                || _whitelist.IsWhitelistPass(theme.BlacklistedModules, module)
                || ConflictsWithInbuilt(ent, module))
                shed.Add(module);
        }

        var complexity = GetComplexity(ent) - shed.Sum(m => m.Comp.Complexity);
        for (var i = removable.Count - 1; i >= 0 && complexity > theme.ComplexityMax; i--)
        {
            if (shed.Contains(removable[i]))
                continue;

            shed.Add(removable[i]);
            complexity -= removable[i].Comp.Complexity;
        }

        foreach (var module in shed)
        {
            DetachModule(ent, module);
            StowOrDrop(ent, module);
            removed?.Add(module);
        }
    }

    /// <summary>Takes out whatever a part holds, such as a gas tank, a hat or clothing it displaced.</summary>
    private void EmptyPart(Entity<ModSuitComponent> ent, EntityUid part)
    {
        foreach (var container in _container.GetAllContainers(part).ToArray())
        {
            foreach (var item in container.ContainedEntities.ToArray())
            {
                if (HasComp<ItemComponent>(item) && _container.Remove(item, container, force: true))
                    StowOrDrop(ent, item);
            }
        }
    }

    /// <summary>Puts an item in the suit's storage, or next to whoever wears the suit if it doesn't fit.</summary>
    private void StowOrDrop(Entity<ModSuitComponent> ent, EntityUid item)
    {
        if (!TryComp<StorageComponent>(ent, out var storage)
            || !_storage.Insert(ent, item, out _, storageComp: storage, playSound: false))
            _transform.DropNextTo(item, ent.Comp.Wearer ?? ent.Owner);
    }

    /// <summary>Whether an inbuilt module duplicates or excludes this removable one, as installing it would check.</summary>
    private bool ConflictsWithInbuilt(Entity<ModSuitComponent> ent, Entity<ModModuleComponent> module)
    {
        var proto = MetaData(module).EntityPrototype?.ID;
        foreach (var installed in ent.Comp.ModulesContainer.ContainedEntities)
        {
            if (!TryComp<ModModuleComponent>(installed, out var inbuilt) || inbuilt.Removable)
                continue;

            if (!module.Comp.AllowDuplicates && proto != null && MetaData(installed).EntityPrototype?.ID == proto)
                return true;

            if (_whitelist.IsWhitelistPass(module.Comp.Incompatible, installed)
                || _whitelist.IsWhitelistPass(inbuilt.Incompatible, module))
                return true;
        }

        return false;
    }

    /// <summary>Takes a module out of the suit the way removal does, without a user or popups.</summary>
    private void DetachModule(Entity<ModSuitComponent> ent, Entity<ModModuleComponent> module)
    {
        if (module.Comp.Active)
            SetModuleActive(ent, module, false);

        if (ent.Comp.Wearer is { } wearer)
            RemoveModuleAction(module, wearer);

        _container.Remove(module.Owner, ent.Comp.ModulesContainer);
        module.Comp.Suit = null;
        Dirty(module);

        var ev = new ModModuleRemovedEvent(ent);
        RaiseLocalEvent(module, ref ev);
    }
}
