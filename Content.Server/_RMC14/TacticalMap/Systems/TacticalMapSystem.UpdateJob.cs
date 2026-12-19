using System.Threading;
using System.Threading.Tasks;
using Content.Shared._RMC14.TacticalMap;
using Robust.Shared.CPUJob.JobQueues;

namespace Content.Server._RMC14.TacticalMap;

public sealed partial class TacticalMapSystem
{
    private UpdateJob? _updateJob;

    private void StartUpdate()
    {
        _dirtyTracked.UnionWith(_redirectedTracked);

        // job keeps this set, anything marked dirty from here on waits for the next one
        _updateJob = new UpdateJob(this, _dirtyTracked, _jobCancel.Token);
        _dirtyTracked = new HashSet<EntityUid>();
        _jobQueue.EnqueueJob(_updateJob);
    }

    // only await the job suspend methods in here, anything else can resume off the main thread
    private sealed class UpdateJob(
        TacticalMapSystem system,
        HashSet<EntityUid> tracked,
        CancellationToken cancellation) : Job<bool>(JobTime, cancellation)
    {
        private readonly List<NetEntity> _blips = new();

        protected override async Task<bool> Process()
        {
            foreach (var uid in tracked)
            {
                system.UpdateTracked(uid);
                await SuspendIfOutOfTime();
            }

            foreach (var map in system.GetMaps())
            {
                await UpdateReveals(map);
            }

            return true;
        }

        private async Task UpdateReveals(EntityUid mapId)
        {
            if (!system.TryComp(mapId, out TacticalMapComponent? map))
                return;

            var sides = system.GetSideChannels(map);
            var desired = new Dictionary<EntityUid, Dictionary<NetEntity, TacticalMapBlip>>();
            foreach (var reveal in system.CollectReveals(mapId))
            {
                foreach (var receiver in sides)
                {
                    if (receiver.Comp.Faction != reveal.To)
                        continue;

                    if (!desired.TryGetValue(receiver.FeedUid, out var receiverDesired))
                    {
                        receiverDesired = new Dictionary<NetEntity, TacticalMapBlip>();
                        desired[receiver.FeedUid] = receiverDesired;
                    }

                    foreach (var source in sides)
                    {
                        if (source.Channel == receiver.Channel || source.Comp.Faction != reveal.From)
                            continue;

                        // copied since the feed can change while the job is paused
                        _blips.Clear();
                        _blips.AddRange(source.Feed.Blips.Keys);
                        foreach (var net in _blips)
                        {
                            system.AddReveal(reveal, source, receiver, net, receiverDesired);
                            await SuspendIfOutOfTime();
                        }
                    }
                }
            }

            foreach (var side in sides)
            {
                system.ApplyReveals(side, desired.GetValueOrDefault(side.FeedUid));
                await SuspendIfOutOfTime();
            }
        }
    }
}
