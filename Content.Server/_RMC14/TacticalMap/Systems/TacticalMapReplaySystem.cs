using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.CPUJob.JobQueues.Queues;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.TacticalMap;

public sealed class TacticalMapReplaySystem : EntitySystem
{
    [Dependency] private readonly IAdminManager _admin = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private const double SampleJobTime = 0.001;

    // estimations
    private const int FrameBytes = 8;
    private const int BlipBytes = 16;
    private const int StrokeBytes = 24;
    private const int PointBytes = 8;
    private const int LabelBytes = 32;

    // frames store indices into the channel and icon tables to stay small
    private sealed class Recording
    {
        public string Name = string.Empty;
        public readonly List<TacticalMapReplayChannel> Channels = new();
        public readonly Dictionary<EntityUid, int> ChannelIndices = new();
        public readonly List<SpriteSpecifier.Rsi> Icons = new();
        public readonly Dictionary<SpriteSpecifier.Rsi, int> IconIndices = new();
        public readonly List<TacticalMapReplayCanvas> Canvases = new();
        public readonly List<TacticalMapReplayFrame> Frames = new();
    }

    // await job suspend methods in here, anything else can resume off the main thread
    private sealed class SampleJob(
        TacticalMapReplaySystem system,
        TimeSpan time,
        CancellationToken cancellation) : Job<bool>(SampleJobTime, cancellation)
    {
        private readonly List<EntityUid> _channels = new();
        private readonly List<KeyValuePair<NetEntity, TacticalMapBlip>> _blips = new();

        protected override async Task<bool> Process()
        {
            foreach (var map in system.GetMaps())
            {
                await SampleMap(map);
            }

            return true;
        }

        private async Task SampleMap(EntityUid mapId)
        {
            if (!system.TryComp(mapId, out TacticalMapComponent? map))
                return;

            var recording = system.GetRecording(mapId, map);
            var frame = new List<TacticalMapReplayBlip>();

            // channels & blips copied since they can change while job paused
            _channels.Clear();
            _channels.AddRange(map.Channels.Values);
            foreach (var channelId in _channels)
            {
                if (!system.TryComp(channelId, out TacticalMapChannelComponent? channel) ||
                    channel.LiveFeed is not { } feedId ||
                    !system.TryComp(feedId, out TacticalMapLiveFeedComponent? feed))
                {
                    continue;
                }

                var channelIndex = system.GetChannelIndex(recording, channelId, channel);
                _blips.Clear();
                _blips.AddRange(feed.Blips);
                foreach (var (net, blip) in _blips)
                {
                    // real blip is already recorded on its own channel
                    if ((blip.Flags & TacticalMapBlipFlags.Revealed) != 0)
                        continue;

                    frame.Add(CreateReplayBlip(recording, net, blip, channelIndex));
                    await SuspendIfOutOfTime();
                }
            }

            if (system.TerminatingOrDeleted(mapId))
                return;

            recording.Frames.Add(new TacticalMapReplayFrame((float) time.TotalSeconds, frame));
        }
    }

    // recordings only ever grow, so counts taken at the request keep newer frames out of the transfer
    private readonly record struct TransferMap(int Index, Recording Recording, int FrameCount, int CanvasCount);

    private sealed class Transfer(ICommonSession session, int requestId)
    {
        public readonly ICommonSession Session = session;
        public readonly int RequestId = requestId;
        public readonly Queue<TransferMap> Maps = new();
        public int FrameIndex;
        public int CanvasIndex;
        public int InFlight;
    }

    private readonly Dictionary<EntityUid, Recording> _recordings = new();
    private readonly Dictionary<ICommonSession, TimeSpan> _nextRequest = new();
    private readonly Dictionary<ICommonSession, Transfer> _transfers = new();
    private readonly Queue<Transfer> _transferQueue = new();
    private readonly JobQueue _sampleQueue = new(SampleJobTime);
    private CancellationTokenSource _sampleCancel = new();
    private SampleJob? _sampleJob;
    private bool _publicAfterRound;
    private TimeSpan _sampleEvery;
    private TimeSpan _requestCooldown;
    private TimeSpan _nextSample;
    private int _chunkBytes;
    private int _chunksInFlight;
    private int _chunksPerTick;
    private int _nextRequestId;

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeNetworkEvent<TacticalMapReplayAckEvent>(OnAck);
        SubscribeNetworkEvent<TacticalMapReplayCancelEvent>(OnCancel);

        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplayPublicAfterRound, v => _publicAfterRound = v, true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplaySampleSeconds, v => _sampleEvery = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplayRequestCooldownSeconds, v => _requestCooldown = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplayChunkBytes, v => _chunkBytes = v, true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplayChunksInFlight, v => _chunksInFlight = v, true);
        Subs.CVar(_config, RMCCVars.RMCTacticalMapReplayChunksPerTick, v => _chunksPerTick = v, true);
    }

    public override void Shutdown()
    {
        _sampleCancel.Cancel();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _sampleCancel.Cancel();
        _sampleCancel = new CancellationTokenSource();
        _sampleJob = null;
        _recordings.Clear();
        _nextRequest.Clear();
        _transfers.Clear();
        _transferQueue.Clear();
        _nextSample = TimeSpan.Zero;
    }

    private void OnAck(TacticalMapReplayAckEvent ev, EntitySessionEventArgs args)
    {
        if (_transfers.TryGetValue(args.SenderSession, out var transfer) && transfer.RequestId == ev.RequestId)
            transfer.InFlight = Math.Max(0, transfer.InFlight - 1);
    }

    private void OnCancel(TacticalMapReplayCancelEvent ev, EntitySessionEventArgs args)
    {
        if (_transfers.TryGetValue(args.SenderSession, out var transfer) && transfer.RequestId == ev.RequestId)
            _transfers.Remove(args.SenderSession);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        if (time >= _nextSample && _sampleJob is not { Status: not JobStatus.Finished })
        {
            _nextSample = time + _sampleEvery;
            _sampleJob = new SampleJob(this, time, _sampleCancel.Token);
            _sampleQueue.EnqueueJob(_sampleJob);
        }

        _sampleQueue.Process();
        UpdateTransfers();
    }

    private List<EntityUid> GetMaps()
    {
        var result = new List<EntityUid>();
        var maps = EntityQueryEnumerator<TacticalMapComponent>();
        while (maps.MoveNext(out var uid, out _))
        {
            result.Add(uid);
        }

        return result;
    }

    public void RecordCanvas(
        EntityUid map,
        EntityUid channelId,
        List<TacticalMapStroke> strokes,
        Dictionary<Vector2i, TacticalMapLabelData> labels)
    {
        if (!TryComp(map, out TacticalMapComponent? mapComp) ||
            !TryComp(channelId, out TacticalMapChannelComponent? channel))
        {
            return;
        }

        var recording = GetRecording(map, mapComp);
        recording.Canvases.Add(new TacticalMapReplayCanvas(
            (float) _timing.CurTime.TotalSeconds,
            GetChannelIndex(recording, channelId, channel),
            new List<TacticalMapStroke>(strokes),
            new Dictionary<Vector2i, TacticalMapLabelData>(labels)));
    }

    public bool TryRequestReplay(ICommonSession session, string? mapName, out string? reason)
    {
        if (!CanAccessReplay(session, out reason))
            return false;

        var time = _timing.CurTime;
        if (_nextRequest.TryGetValue(session, out var next) && time < next)
        {
            reason = $"You must wait {(int) Math.Ceiling((next - time).TotalSeconds)} more seconds before requesting another replay.";
            return false;
        }

        _nextRequest[session] = time + _requestCooldown;
        SendReplay(session, mapName);
        return true;
    }

    public bool CanAccessReplay(ICommonSession session, out string? reason)
    {
        if (_admin.HasAdminFlag(session, AdminFlags.Admin))
        {
            reason = null;
            return true;
        }

        if (!_publicAfterRound)
        {
            reason = "Tactical map replays are only available to admins.";
            return false;
        }

        if (_gameTicker.RunLevel != GameRunLevel.PostRound)
        {
            reason = "Tactical map replays are only available after the round has ended.";
            return false;
        }

        reason = null;
        return true;
    }

    private void SendReplay(ICommonSession session, string? mapName)
    {
        var requestId = ++_nextRequestId;
        var transfer = new Transfer(session, requestId);
        var maps = new List<TacticalMapReplayMap>();
        foreach (var (mapId, recording) in _recordings)
        {
            if (!string.IsNullOrWhiteSpace(mapName) &&
                !string.Equals(recording.Name, mapName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var frameCount = recording.Frames.Count;
            var canvasCount = recording.Canvases.Count;
            if (frameCount > 0 || canvasCount > 0)
                transfer.Maps.Enqueue(new TransferMap(maps.Count, recording, frameCount, canvasCount));

            maps.Add(new TacticalMapReplayMap(
                GetNetEntity(mapId),
                recording.Name,
                new List<TacticalMapReplayChannel>(recording.Channels),
                new List<SpriteSpecifier.Rsi>(recording.Icons),
                frameCount,
                canvasCount));
        }

        RaiseNetworkEvent(new TacticalMapReplayHeaderEvent(requestId, maps), session);

        // replaces any transfer still going to this session
        _transfers[session] = transfer;
        _transferQueue.Enqueue(transfer);
    }

    private void UpdateTransfers()
    {
        var budget = _chunksPerTick;
        for (var i = _transferQueue.Count; i > 0 && budget > 0; i--)
        {
            var transfer = _transferQueue.Dequeue();
            if (!_transfers.TryGetValue(transfer.Session, out var current) || current != transfer)
                continue;

            if (transfer.Maps.Count == 0 || transfer.Session.Status == SessionStatus.Disconnected)
            {
                _transfers.Remove(transfer.Session);
                continue;
            }

            if (transfer.InFlight < Math.Max(1, _chunksInFlight))
            {
                SendChunk(transfer);
                budget--;
            }

            _transferQueue.Enqueue(transfer);
        }
    }

    private void SendChunk(Transfer transfer)
    {
        var map = transfer.Maps.Peek();
        var recording = map.Recording;
        var frames = new List<TacticalMapReplayFrame>();
        var canvases = new List<TacticalMapReplayCanvas>();
        var size = 0;
        var done = false;

        // frames & canvases go out in time order so whats arrived so far can already be played
        do
        {
            var hasFrame = transfer.FrameIndex < map.FrameCount;
            var hasCanvas = transfer.CanvasIndex < map.CanvasCount;
            if (hasCanvas &&
                (!hasFrame || recording.Canvases[transfer.CanvasIndex].Time <= recording.Frames[transfer.FrameIndex].Time))
            {
                var canvas = recording.Canvases[transfer.CanvasIndex++];
                canvases.Add(canvas);
                size += EstimateSize(canvas);
            }
            else if (hasFrame)
            {
                var frame = recording.Frames[transfer.FrameIndex++];
                frames.Add(frame);
                size += FrameBytes + frame.Blips.Count * BlipBytes;
            }
            else
            {
                done = true;
            }
        } while (!done && size < _chunkBytes);

        transfer.InFlight++;
        RaiseNetworkEvent(new TacticalMapReplayChunkEvent(transfer.RequestId, map.Index, frames, canvases), transfer.Session);

        if (transfer.FrameIndex < map.FrameCount || transfer.CanvasIndex < map.CanvasCount)
            return;

        transfer.Maps.Dequeue();
        transfer.FrameIndex = 0;
        transfer.CanvasIndex = 0;
    }

    private static int EstimateSize(TacticalMapReplayCanvas canvas)
    {
        var size = FrameBytes;
        foreach (var stroke in canvas.Strokes)
        {
            size += StrokeBytes + stroke.Points.Count * PointBytes;
        }

        foreach (var label in canvas.Labels.Values)
        {
            size += LabelBytes + label.Text.Length;
        }

        return size;
    }

    private Recording GetRecording(EntityUid map, TacticalMapComponent mapComp)
    {
        if (!_recordings.TryGetValue(map, out var recording))
        {
            recording = new Recording();
            _recordings[map] = recording;
        }

        recording.Name = string.IsNullOrWhiteSpace(mapComp.DisplayName) ? Name(map) : mapComp.DisplayName;
        return recording;
    }

    private int GetChannelIndex(Recording recording, EntityUid channelId, TacticalMapChannelComponent channel)
    {
        if (recording.ChannelIndices.TryGetValue(channelId, out var index))
            return index;

        index = recording.Channels.Count;
        recording.Channels.Add(new TacticalMapReplayChannel(Name(channelId), channel.Color, channel.LiveFeed != null));
        recording.ChannelIndices[channelId] = index;
        return index;
    }

    private static int GetIconIndex(Recording recording, SpriteSpecifier.Rsi icon)
    {
        if (recording.IconIndices.TryGetValue(icon, out var index))
            return index;

        index = recording.Icons.Count;
        recording.Icons.Add(icon);
        recording.IconIndices[icon] = index;
        return index;
    }

    private static TacticalMapReplayBlip CreateReplayBlip(
        Recording recording,
        NetEntity net,
        TacticalMapBlip blip,
        int channelIndex)
    {
        return new TacticalMapReplayBlip(
            net.Id,
            (short) blip.Indices.X,
            (short) blip.Indices.Y,
            (ushort) GetIconIndex(recording, blip.Icon),
            blip.Background is { } background
                ? (ushort) GetIconIndex(recording, background)
                : TacticalMapReplayBlip.NoBackground,
            PackColor(blip.Color),
            (byte) blip.Flags,
            (byte) channelIndex);
    }

    private static uint PackColor(Color color)
    {
        return SharedTacticalMapSystem.PackColor(color);
    }
}
