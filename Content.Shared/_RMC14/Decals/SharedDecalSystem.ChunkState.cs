using System.Diagnostics.CodeAnalysis;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Decals;

public abstract partial class SharedDecalSystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int MaxTrackedDecalIds = 197;

    private void InitializeChunkNetworking()
    {
        Factory.RegisterNetworkedFields<DecalChunkComponent>(nameof(DecalChunkComponent.Decals));
        SubscribeLocalEvent<DecalChunkComponent, ComponentGetState>(OnChunkGetState);
        SubscribeLocalEvent<DecalChunkComponent, ComponentHandleState>(OnChunkHandleState);
    }

    protected void RecordDecalChange(DecalChunkComponent chunk, ushort id)
    {
        var tick = _timing.CurTick;
        if (tick <= chunk.CreationTick)
            return;

        var changes = chunk.ChangeTicks ??= new();
        // Keep the most recently changed IDs at the end
        changes.Remove(id);

        if (changes.Count == MaxTrackedDecalIds)
        {
            chunk.LastDiscardedChangeTick = changes.GetAt(0).Value;
            changes.RemoveAt(0);
        }

        changes.Add(id, tick);
    }

    private void OnChunkGetState(Entity<DecalChunkComponent> ent, ref ComponentGetState args)
    {
        if (TryGetChunkDelta(ent.Comp, args.FromTick, out var delta))
        {
            args.State = delta;
            return;
        }

        // Copy the client dictionary so predicted edits don't change the snapshot
        var decals = ent.Comp.Decals;
        args.State = new DecalChunkState(_net.IsClient ? decals.ShallowClone() : decals);
    }

    private static bool TryGetChunkDelta(DecalChunkComponent chunk, GameTick fromTick, [NotNullWhen(true)] out DecalChunkDeltaState? delta)
    {
        delta = null;

        if (chunk.ChangeTicks is not { } changes || fromTick <= chunk.CreationTick ||
            fromTick < chunk.LastUnclassifiedDirty || fromTick < chunk.LastDiscardedChangeTick)
            return false;

        var start = changes.Count;
        while (start > 0 && changes.GetAt(start - 1).Value > fromTick)
        {
            start--;
        }

        var count = changes.Count - start;
        if (count == 0)
            return false;

        // Null means the decal was removed
        var changesToSend = new KeyValuePair<ushort, Decal?>[count];
        for (var i = 0; i < count; i++)
        {
            var id = changes.GetAt(start + i).Key;
            changesToSend[i] = new(id, chunk.Decals.GetValueOrDefault(id));
        }

        delta = new DecalChunkDeltaState(changesToSend);
        return true;
    }

    private void OnChunkHandleState(Entity<DecalChunkComponent> ent, ref ComponentHandleState args)
    {
        switch (args.Current)
        {
            case DecalChunkState state:
                ent.Comp.Decals.Clear();
                ent.Comp.Decals.EnsureCapacity(state.Decals.Count);
                foreach (var (id, decal) in state.Decals)
                {
                    ent.Comp.Decals.Add(id, decal);
                }
                break;
            case DecalChunkDeltaState delta:
                delta.ApplyTo(ent.Comp.Decals);
                break;
            default:
                return;
        }

        ent.Comp.NextPredictedDecal = ushort.MaxValue;
    }
}
