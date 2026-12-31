using System.Globalization;
using System.Numerics;
using System.Reflection;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;

internal sealed class Entity
{
    public string Name = "", Proto = "", Faction = "other";
    public NetEntity Parent;
    public Vector2 Position;
    public Angle Rotation;
    public bool IsGrid, IsMap, IsGhost;
    public double Created;
}

internal sealed class Importer
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] Factions = { "marine", "xeno", "survivor", "other" };
    private static readonly Dictionary<(Type, string), MemberInfo> Members = new();

    private readonly Database _db;
    private readonly bool _keepNone, _keepAll;

    private readonly Dictionary<NetEntity, Entity> _entities = new();
    private readonly Dictionary<Guid, (string Name, NetEntity? Body)> _players = new();
    private readonly HashSet<NetEntity> _mobs = new();

    private readonly Dictionary<NetEntity, (int Count, Vector2 Min, Vector2 Max)> _grids = new();
    private readonly HashSet<(string Faction, NetEntity Id)> _seen = new(), _controlled = new(), _unplaced = new();

    private Importer(Database db, bool keepNone, bool keepAll)
    {
        _db = db;
        _keepNone = keepNone;
        _keepAll = keepAll;
    }

    public static void Run(string[] args)
    {
        var dbPath = "replays.db";
        var interval = 1.0;
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i] == "--db") dbPath = args[i + 1];
            if (args[i] == "--interval") interval = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var replay = new ReplayReader(args[0], args.Contains("--ignore-hash"));
        using var db = new Database(dbPath);
        if (!db.Begin(Path.GetFileName(args[0]), replay.Meta, args.Contains("--force")))
        {
            Console.WriteLine($"Round from {args[0]} is in the database. Use --force to import it again.");
            return;
        }

        var importer = new Importer(db, args.Contains("--no-raw"), args.Contains("--all-components"));
        importer.Read(replay, interval);
        importer.SaveRemaining();
        db.Commit();

        Console.WriteLine($"Wrote {Path.GetFullPath(dbPath)} in {clock.Elapsed.TotalSeconds:F1}s");
        importer.PrintSummary();
    }

    private void Read(ReplayReader replay, double interval)
    {
        var startTick = uint.Parse(replay.Meta["startTick"]);
        var secondsPerTick = SecondsPerTick(replay, startTick);
        var nextSample = 0.0;

        foreach (var (state, messages) in replay.Ticks())
        {
            var time = Math.Max(0, (long) state.ToSequence.Value - startTick) * secondsPerTick;
            foreach (var message in messages.Messages)
                _db.Message(time, message);

            foreach (var changed in state.EntityStates.Span)
            {
                if (!_entities.TryGetValue(changed.NetEntity, out var entity))
                    _entities[changed.NetEntity] = entity = new Entity { Created = time };

                foreach (var change in changed.ComponentChanges.Span)
                {
                    object? data = change.State;
                    if (data != null)
                        Apply(time, changed.NetEntity, entity, data);
                }
            }

            foreach (var deleted in state.EntityDeletions.Span)
            {
                if (_entities.Remove(deleted, out var gone))
                    Save(deleted, gone, time);
                _mobs.Remove(deleted);
            }

            foreach (var player in state.PlayerStates.Span)
            {
                var id = player.UserId.UserId;
                var current = (player.Name, player.ControlledEntity);
                if (_players.TryGetValue(id, out var old) && old == current)
                    continue;
                _players[id] = current;
                _db.Player(time, id.ToString(), player.Name, player.ControlledEntity?.Id);
            }

            if (time < nextSample)
                continue;
            nextSample = time + interval;
            Sample(time);
        }
    }

    private static double SecondsPerTick(ReplayReader replay, uint startTick)
    {
        if (replay.Final.TryGetValue("endTick", out var end) && replay.Final.TryGetValue("duration", out var length)
            && uint.Parse(end) > startTick)
            return TimeSpan.Parse(length, CultureInfo.InvariantCulture).TotalSeconds / (uint.Parse(end) - startTick);
        return 1.0 / 30;
    }

    // applies a component state to an entity
    private void Apply(double time, NetEntity id, Entity entity, object data)
    {
        var type = data.GetType().Name;

        var viewerNeedsIt = type is "MobStateComponent_AutoState" or "SquadMemberComponent_AutoState"
            or "OriginalRoleComponent_AutoState";
        if (!_keepNone && (_keepAll || viewerNeedsIt))
            _db.Component(time, id.Id, data);

        if (data is MetaDataComponentState meta)
        {
            entity.Name = meta.Name ?? entity.Name;
            entity.Proto = meta.PrototypeId ?? entity.Proto;
            return;
        }

        if (type.StartsWith("XenoComponent_")) entity.Faction = "xeno";
        if (type.StartsWith("MarineComponent_") && entity.Faction != "survivor") entity.Faction = "marine";
        if (type.StartsWith("IntelRescueSurvivorObjectiveComponent")) entity.Faction = "survivor";
        if (entity.Faction != "other")
            _mobs.Add(id);

        if (type.StartsWith("GhostComponent"))
            entity.IsGhost = true;

        switch (type)
        {
            case "TransformComponentState":
                entity.Parent = Get<NetEntity>(data, "ParentID");
                entity.Position = Get<Vector2>(data, "LocalPosition");
                entity.Rotation = Get<Angle>(data, "Rotation");
                break;
            case "TransformComponentDeltaState":
                var fields = Get<ulong>(data, "ChangedFields");
                if ((fields & 1) != 0) entity.Position = Get<Vector2>(data, "LocalPosition");
                if ((fields & 2) != 0) entity.Rotation = Get<Angle>(data, "Rotation");
                if ((fields & 4) != 0) entity.Parent = Get<NetEntity>(data, "ParentID");
                break;
            case "MapGridComponentState" or "MapGridComponentDeltaState":
                entity.IsGrid = true;
                break;
            case "MapComponentState":
                entity.IsMap = true;
                break;
        }
    }

    // evil fucking version agnostic name lookup
    private static T Get<T>(object state, string name)
    {
        var key = (state.GetType(), name);
        if (!Members.TryGetValue(key, out var member))
            Members[key] = member = (MemberInfo?) key.Item1.GetField(name, Any) ?? key.Item1.GetProperty(name, Any)!;
        return (T) (member is FieldInfo field ? field.GetValue(state) : ((PropertyInfo) member).GetValue(state))!;
    }

    // sample all bodies and record owners
    private void Sample(double time)
    {
        var owners = new Dictionary<NetEntity, string>();
        foreach (var (name, body) in _players.Values)
            if (body is { } owned)
                owners[owned] = name;

        foreach (var id in _mobs.Union(owners.Keys))
        {
            if (!_entities.TryGetValue(id, out var mob) || mob.IsGhost || mob.Proto.Contains("Observer"))
                continue;

            _seen.Add((mob.Faction, id));
            if (owners.TryGetValue(id, out var player))
                _controlled.Add((mob.Faction, id));

            if (!TryFindGrid(mob, out var grid, out var position))
            {
                _unplaced.Add((mob.Faction, id));
                continue;
            }

            _db.Movement(time, player, id.Id, mob.Name, mob.Proto, mob.Faction, grid.Id, position.X, position.Y);
            var bounds = _grids.GetValueOrDefault(grid, (0, position, position));
            _grids[grid] = (bounds.Item1 + 1, Vector2.Min(bounds.Item2, position), Vector2.Max(bounds.Item3, position));
        }
    }

    // positions are relative to the parent, so we need to "climb" out of lockers and vehicles
    private bool TryFindGrid(Entity mob, out NetEntity grid, out Vector2 position)
    {
        position = mob.Position;
        grid = mob.Parent;
        for (var depth = 0; depth < 32 && _entities.TryGetValue(grid, out var parent); depth++)
        {
            if (parent.IsGrid || parent.IsMap)
                return true;
            position = parent.Position + parent.Rotation.RotateVec(position);
            grid = parent.Parent;
        }

        return false;
    }

    private void Save(NetEntity id, Entity e, double? deleted) =>
        _db.Entity(id.Id, e.Name, e.Proto, e.Faction, e.Created, deleted);

    private void SaveRemaining()
    {
        foreach (var (id, entity) in _entities)
            Save(id, entity, null);

        foreach (var (id, grid) in _grids)
        {
            _entities.TryGetValue(id, out var entity);
            _db.Grid(id.Id, entity?.Name, entity?.IsMap ?? false, grid.Count);
        }
    }

    private void PrintSummary()
    {
        foreach (var faction in Factions)
            Console.WriteLine($"{faction}: {_seen.Count(x => x.Faction == faction)} bodies, " +
                              $"{_controlled.Count(x => x.Faction == faction)} player-controlled, " +
                              $"{_unplaced.Count(x => x.Faction == faction)} could not be placed at least once");

        foreach (var (id, grid) in _grids.OrderByDescending(x => x.Value.Count))
        {
            _entities.TryGetValue(id, out var e);
            Console.WriteLine($"grid {id.Id} \"{e?.Name}\" map={e?.IsMap} grid={e?.IsGrid} samples={grid.Count} " +
                              $"x {grid.Min.X:F0}..{grid.Max.X:F0}, y {grid.Min.Y:F0}..{grid.Max.Y:F0}");
        }
    }
}
