namespace Content.Shared.Stacks;

public abstract partial class SharedStackSystem
{
    /// <summary>
    /// Moves what fits of one stack onto another, by the rules a click in the world goes by. False if nothing moved.
    /// </summary>
    public bool WgMergeInto(EntityUid from, EntityUid into)
    {
        return TryMergeStacks(from, into, out _);
    }
}
