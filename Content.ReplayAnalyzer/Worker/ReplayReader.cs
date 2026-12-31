using System.IO.Compression;
using System.Reflection;
using Robust.Shared.GameStates;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Reflection;
using Robust.Shared.Replays;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

internal sealed partial class ReplayReflection : ReflectionManager
{
    protected override IEnumerable<string> TypePrefixes => new[] { "", "Robust.Shared.", "Content.Shared." };
}

internal sealed partial class ReplaySerializer : RobustSerializer;

// a stub for inetworkmanager or something
public class NetStub : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "get_IsClient")
            return true;
        var type = method.ReturnType;
        return type != typeof(void) && type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}

public sealed class ReplayReader : IDisposable
{
    private readonly ZipArchive _zip;
    private readonly ReplaySerializer _serializer;
    public readonly Dictionary<string, string> Meta;
    public readonly Dictionary<string, string> Final;

    public ReplayReader(string path, bool ignoreHash)
    {
        _zip = ZipFile.OpenRead(path);
        Meta = Yaml("replay.yml");
        Final = Yaml("replay_final.yml");

        var deps = IoCManager.InitThread();
        deps.Register<ILogManager, LogManager>();
        deps.Register<IReflectionManager, ReplayReflection>();
        deps.RegisterInstance<INetManager>(DispatchProxy.Create<INetManager, NetStub>());
        deps.Register<IRobustMappedStringSerializer, RobustMappedStringSerializer>();
        deps.Register<ReplaySerializer, ReplaySerializer>();
        deps.BuildGraph();

        deps.Resolve<IReflectionManager>().LoadAssemblies(
            Assembly.Load("Robust.Shared"),
            Assembly.Load("Robust.Shared.Maths"),
            Assembly.Load("Content.Shared"),
            Assembly.Load("Content.Shared.Database")
        );

        _serializer = deps.Resolve<ReplaySerializer>();
        _serializer.Initialize();

        var ours = _serializer.GetSerializableTypesHashString();
        if (!ours.Equals(Meta["typeHash"], StringComparison.OrdinalIgnoreCase))
        {
            var message = $"Type hash mismatch. Replay: {Meta["typeHash"]}, this build: {ours}. " + $"Check out fork version {Meta.GetValueOrDefault("buildForkVersion")} and rebuild.";
            if (!ignoreHash)
                throw new InvalidDataException(message);
            Console.Error.WriteLine(message);
        }

        using var strings = new MemoryStream();
        using (var s = Entry("strings.dat")!.Open())
            s.CopyTo(strings);
        deps.Resolve<IRobustMappedStringSerializer>().SetPackage(Convert.FromHexString(Meta["stringHash"]), strings.ToArray());
    }

    private ZipArchiveEntry? Entry(string name) => _zip.GetEntry("_replay/" + name);

    private Dictionary<string, string> Yaml(string name)
    {
        var result = new Dictionary<string, string>();
        if (Entry(name) is not { } entry)
            return result;
        using var reader = new StreamReader(entry.Open());
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(':', 2);
            if (parts.Length == 2)
                result[parts[0].Trim()] = parts[1].Trim().Trim('"', '\'');
        }
        return result;
    }

    // long rounds don't have to fit in memory
    public IEnumerable<(GameState State, ReplayMessage Messages)> Ticks()
    {
        for (var i = 0; Entry($"data_{i}.dat") is { } entry; i++)
        {
            using var file = entry.Open();
            var header = new byte[4]; // uncompressed length
            file.ReadExactly(header);
            var data = new MemoryStream(BitConverter.ToInt32(header));
            using (var zstd = new ZStdDecompressStream(file, false))
                zstd.CopyTo(data);
            data.Position = 0;

            while (data.Position < data.Length)
            {
                _serializer.DeserializeDirect(data, out GameState state);
                _serializer.DeserializeDirect(data, out ReplayMessage messages);
                yield return (state, messages);
            }
        }
    }

    public void Dispose() => _zip.Dispose();
}
