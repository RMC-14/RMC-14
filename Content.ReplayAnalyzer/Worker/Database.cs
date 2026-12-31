using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Robust.Shared.GameObjects;

internal sealed class Database : IDisposable
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS replays (id INTEGER PRIMARY KEY, name TEXT UNIQUE, meta TEXT);
        CREATE TABLE IF NOT EXISTS entities (replay INTEGER, entity INTEGER, name TEXT, prototype TEXT, faction TEXT, created REAL, deleted REAL);
        CREATE TABLE IF NOT EXISTS components (replay INTEGER, seconds REAL, entity INTEGER, type TEXT, data TEXT);
        CREATE TABLE IF NOT EXISTS messages (replay INTEGER, seconds REAL, type TEXT, data TEXT);
        CREATE TABLE IF NOT EXISTS players (replay INTEGER, seconds REAL, user TEXT, name TEXT, entity INTEGER);
        CREATE TABLE IF NOT EXISTS movement (replay INTEGER, seconds REAL, player TEXT, entity INTEGER, character TEXT,
            prototype TEXT, faction TEXT, grid INTEGER, x REAL, y REAL);
        CREATE TABLE IF NOT EXISTS grids (replay INTEGER, grid INTEGER, name TEXT, is_map INTEGER, samples INTEGER);
        """;

    private const string Indexes = """
        CREATE INDEX IF NOT EXISTS movement_lookup ON movement (replay, grid, entity, seconds);
        CREATE INDEX IF NOT EXISTS component_lookup ON components (replay, entity, seconds);
        """;

    private static readonly string[] Tables = { "entities", "components", "messages", "players", "movement", "grids" };
    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private readonly SqliteConnection _db;
    private readonly Dictionary<string, SqliteCommand> _inserts = new();
    private SqliteTransaction? _transaction;
    private long _replay;

    // writing happens on a second thread
    private readonly BlockingCollection<Action> _queue = new(20_000);
    private readonly Dictionary<Type, (string, FieldInfo)[]> _fields = new();
    private Task? _writer;
    private Exception? _error;

    public Database(string path)
    {
        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();
        Run("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA cache_size=-65536");
        Run(Schema);
    }

    public void Dispose()
    {
        Finish();
        foreach (var command in _inserts.Values)
            command.Dispose();
        _transaction?.Dispose(); // prevents half-finished imports from saving
        _db.Dispose();
    }

    private object? Run(string sql, params object?[] values)
    {
        using var command = _db.CreateCommand();
        command.Transaction = _transaction;
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++)
            command.Parameters.AddWithValue($"$p{i}", values[i] ?? DBNull.Value);
        return command.ExecuteScalar();
    }

    /// <summary>
    /// Starts the
    /// </summary>
    /// <param name="name"></param>
    /// <param name="meta"></param>
    /// <param name="force"></param>
    /// <returns>false if replay is already stored</returns>
    public bool Begin(string name, Dictionary<string, string> meta, bool force)
    {
        _transaction = _db.BeginTransaction();
        if (Run("SELECT id FROM replays WHERE name = $p0", name) is long existing)
        {
            if (!force)
                return false;
            foreach (var table in Tables)
                Run($"DELETE FROM {table} WHERE replay = $p0", existing);
            Run("DELETE FROM replays WHERE id = $p0", existing);
        }

        Run("INSERT INTO replays (name, meta) VALUES ($p0, $p1)", name, JsonSerializer.Serialize(meta));
        _replay = (long) Run("SELECT last_insert_rowid()")!;
        _writer = Task.Factory.StartNew(Drain, TaskCreationOptions.LongRunning);
        return true;
    }

    private void Drain()
    {
        foreach (var write in _queue.GetConsumingEnumerable())
        {
            if (_error != null)
                continue; // keep draining, or the reader would hang on a full queue
            try { write(); }
            catch (Exception e) { _error = e; }
        }
    }

    private void Finish()
    {
        _queue.CompleteAdding();
        _writer?.Wait();
    }

    public void Commit()
    {
        Finish();
        if (_error != null)
            throw new InvalidOperationException("Database write failed.", _error);
        Run(Indexes); // cheaper to build after inserting
        _transaction!.Commit();
    }

    private void Insert(string table, params object?[] values) => _queue.Add(() => InsertNow(table, values));

    private void InsertNow(string table, params object?[] values)
    {
        if (!_inserts.TryGetValue(table, out var command))
        {
            command = _db.CreateCommand();
            command.Transaction = _transaction;
            var names = Enumerable.Range(0, values.Length + 1).Select(i => $"$p{i}").ToArray();
            command.CommandText = $"INSERT INTO {table} VALUES ({string.Join(",", names)})";
            foreach (var name in names)
                command.Parameters.AddWithValue(name, DBNull.Value);
            _inserts[table] = command;
        }

        command.Parameters[0].Value = _replay;
        for (var i = 0; i < values.Length; i++)
            command.Parameters[i + 1].Value = values[i] ?? DBNull.Value;
        command.ExecuteNonQuery();
    }

    public void Entity(int id, string name, string proto, string faction, double created, double? deleted) =>
        Insert("entities", id, name, proto, faction, created, deleted);

    public void Component(double time, int entity, object state) =>
        _queue.Add(() => InsertNow("components", time, entity, state.GetType().Name, ToJson(state)));

    public void Message(double time, object message) =>
        _queue.Add(() => InsertNow("messages", time, message.GetType().Name, ToJson(message)));

    public void Player(double time, string user, string name, int? entity) =>
        Insert("players", time, user, name, entity);

    public void Movement(double time, string? player, int entity, string character, string proto, string faction,
        int grid, float x, float y) =>
        Insert("movement", time, player ?? "", entity, character, proto, faction, grid, x, y);

    public void Grid(int grid, string? name, bool isMap, int samples) =>
        Insert("grids", grid, name, isMap, samples);

    private string ToJson(object value) => JsonSerializer.Serialize(Plain(value, 0), Json);

    private (string, FieldInfo)[] Fields(Type type)
    {
        if (_fields.TryGetValue(type, out var cached))
            return cached;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var found = new List<(string, FieldInfo)>();
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            foreach (var field in t.GetFields(flags))
                found.Add((field.Name.Replace("<", "").Replace(">k__BackingField", ""), field));
        }
        return _fields[type] = found.ToArray();
    }

    /// <summary>
    /// converts a game object to a generic object with recursion
    /// </summary>
    /// <param name="value"></param>
    /// <param name="depth"></param>
    /// <returns>an object that can serialized to JSON</returns>
    private object? Plain(object? value, int depth)
    {
        switch (value)
        {
            case null: return null;
            case string or bool or byte or sbyte or short or ushort or int or uint or long or ulong
                or float or double or decimal or byte[]: return value;
            case NetEntity entity: return entity.Id;
            case Enum or char or Type or Delegate or IntPtr or UIntPtr or Guid or DateTime or TimeSpan:
                return value.ToString();
        }

        if (depth > 8)
            return "<too deep>";

        try
        {
            if (value is IDictionary map)
            {
                var pairs = new List<object?>();
                foreach (DictionaryEntry pair in map)
                    pairs.Add(new[] { Plain(pair.Key, depth + 1), Plain(pair.Value, depth + 1) });
                return pairs;
            }

            if (value is IEnumerable items)
                return items.Cast<object?>().Select(x => Plain(x, depth + 1)).ToList();

            var result = new Dictionary<string, object?>();
            foreach (var (name, field) in Fields(value.GetType()))
                result.TryAdd(name, Plain(field.GetValue(value), depth + 1));
            return result;
        }
        catch (Exception e)
        {
            return $"<unreadable: {e.GetType().Name}>";
        }
    }
}
