using Content.Shared.Mobs.Components;

namespace Content.Shared.Mobs.Systems;

public partial class MobStateSystem
{
    /// <summary>
    /// Takes death away from a body, or gives it back. False if nothing changed: it had none to take, or has it already.
    /// The one who gives it back decides whether the body should be dead by now.
    /// </summary>
    public bool SetCanDie(Entity<MobStateComponent?> body, bool can)
    {
        if (!_mobStateQuery.Resolve(body, ref body.Comp, false)
            || !(can ? body.Comp.AllowedStates.Add(MobState.Dead) : body.Comp.AllowedStates.Remove(MobState.Dead)))
        {
            return false;
        }

        Dirty(body);
        return true;
    }
}
