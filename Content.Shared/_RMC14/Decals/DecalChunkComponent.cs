using Robust.Shared.Serialization;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Decals;

public sealed partial class DecalChunkComponent : IComponentDelta
{
    // Keep IDs in order of their last change, including removals
    internal OrderedDictionary<ushort, GameTick>? ChangeTicks;
    internal GameTick LastDiscardedChangeTick;

    public GameTick LastUnclassifiedDirty { get; set; }
    public GameTick[] LastModifiedFields { get; set; } = default!;
}

[Serializable, NetSerializable]
internal sealed class DecalChunkState(Dictionary<ushort, Decal> decals) : ComponentState
{
    public readonly Dictionary<ushort, Decal> Decals = decals;
}

[Serializable, NetSerializable]
internal sealed class DecalChunkDeltaState(KeyValuePair<ushort, Decal?>[] changes) : ComponentState, IComponentDeltaState<DecalChunkState>
{
    private readonly KeyValuePair<ushort, Decal?>[] _changes = changes;

    public void ApplyTo(Dictionary<ushort, Decal> decals)
    {
        foreach (var (id, decal) in _changes)
        {
            if (decal == null)
                decals.Remove(id);
            else
                decals[id] = decal;
        }
    }

    public void ApplyToFullState(DecalChunkState state)
    {
        ApplyTo(state.Decals);
    }

    public DecalChunkState CreateNewFullState(DecalChunkState state)
    {
        var decals = state.Decals.ShallowClone();
        ApplyTo(decals);

        return new DecalChunkState(decals);
    }
}
