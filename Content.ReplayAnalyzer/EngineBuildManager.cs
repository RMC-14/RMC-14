using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

internal static class EngineBuildManager
{
    private const string ManifestUrl =
        "https://robust-builds.cdn.spacestation14.com/manifest.json";

    private static readonly HttpClient Http = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly string CacheRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Content.ReplayAnalyzer", "cache"));

    public static async Task<string> EnsureInstalledForReplayAsync(
        string replayPath,
        CancellationToken cancellationToken = default)
    {
        string version;

        using (var zip = ZipFile.OpenRead(replayPath))
        {
            var entry = zip.GetEntry("_replay/replay.yml")
                ?? zip.GetEntry("_replay/replay_final.yml")
                ?? throw new InvalidDataException("Replay metadata not found.");

            using var reader = new StreamReader(entry.Open());
            var metadata = new Dictionary<string, string>();

            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                var parts = line.Split(':', 2);
                if (parts.Length == 2)
                    metadata[parts[0].Trim()] = parts[1].Trim().Trim('"', '\'');
            }

            if (!metadata.TryGetValue("engineVersion", out version!))
                throw new InvalidDataException("Replay metadata has no engineVersion.");
        }

        return await EnsureInstalledAsync(version, cancellationToken);
    }

    public static async Task<string> EnsureInstalledAsync(
        string version,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(CacheRoot);

        var installDirectory = Path.Combine(CacheRoot, version);
        var marker = Path.Combine(installDirectory, ".installed");

        if (File.Exists(marker) &&
            File.Exists(Path.Combine(installDirectory, "Robust.Shared.dll")))
        {
            Console.WriteLine($"Using cached Robust engine {version}.");
            return installDirectory;
        }

        Console.WriteLine($"Resolving Robust engine {version}...");

        using var manifestResponse = await Http.GetAsync(
            ManifestUrl,
            cancellationToken);

        manifestResponse.EnsureSuccessStatusCode();

        await using var manifestStream =
            await manifestResponse.Content.ReadAsStreamAsync(cancellationToken);

        var manifest = await JsonSerializer.DeserializeAsync<
            Dictionary<string, EngineVersionInfo>>(
            manifestStream,
            JsonOptions,
            cancellationToken);

        if (manifest == null || !manifest.TryGetValue(version, out var info))
            throw new InvalidDataException(
                $"Engine version {version} was not found in the Robust manifest.");

        var resolvedVersion = version;

        var rid = GetPlatformRid(info.Platforms.Keys);

        if (!info.Platforms.TryGetValue(rid, out var build))
            throw new InvalidDataException($"No compatible engine build found for {RuntimeInformation.RuntimeIdentifier}.");

        var resolvedDirectory = Path.Combine(CacheRoot, resolvedVersion);
        var resolvedMarker = Path.Combine(resolvedDirectory, ".installed");

        if (File.Exists(resolvedMarker) && File.Exists(Path.Combine(resolvedDirectory, "Robust.Shared.dll")))
        {
            Console.WriteLine($"Using cached Robust engine {resolvedVersion}.");
            return resolvedDirectory;
        }

        Console.WriteLine($"Downloading Robust engine {resolvedVersion} ({rid})...");
        Console.WriteLine($"URL: {build.Url}");

        var temporaryZip = Path.Combine(
            CacheRoot,
            $"{resolvedVersion}.{Guid.NewGuid():N}.zip");

        var temporaryDirectory = Path.Combine(
            CacheRoot,
            $"{resolvedVersion}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var response = await Http.GetAsync(
                build.Url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken))
            {
                response.EnsureSuccessStatusCode();

                await using var source =
                    await response.Content.ReadAsStreamAsync(cancellationToken);

                await using var destination = new FileStream(
                    temporaryZip,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous);

                await source.CopyToAsync(destination, cancellationToken);
            }

            Console.WriteLine("Verifying engine archive SHA256...");

            await using (var archiveStream = File.OpenRead(temporaryZip))
            {
                var actualHash = Convert.ToHexString(
                    await SHA256.HashDataAsync(archiveStream, cancellationToken));

                if (!actualHash.Equals(
                        build.Sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"Engine archive SHA256 mismatch. Expected {build.Sha256}, got {actualHash}.");
                }
            }

            Console.WriteLine("Extracting engine archive...");

            Directory.CreateDirectory(temporaryDirectory);

            ZipFile.ExtractToDirectory(
                temporaryZip,
                temporaryDirectory);

            if (!Directory.Exists(temporaryDirectory) || !Directory.EnumerateFiles(
                temporaryDirectory,
                "Robust.Shared.dll",
                SearchOption.AllDirectories).Any())
            {
                throw new InvalidDataException(
                    "Downloaded engine archive does not contain Robust.Shared.dll.");
            }

            await File.WriteAllTextAsync(
                Path.Combine(temporaryDirectory, ".installed"),
                resolvedVersion,
                cancellationToken);

            if (Directory.Exists(resolvedDirectory))
                Directory.Delete(resolvedDirectory, recursive: true);

            Directory.Move(temporaryDirectory, resolvedDirectory);

            Console.WriteLine($"Engine installed: {resolvedDirectory}");
            return resolvedDirectory;
        }
        finally
        {
            if (File.Exists(temporaryZip))
                File.Delete(temporaryZip);

            if (Directory.Exists(temporaryDirectory))
                Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private static string GetPlatformRid(IEnumerable<string> available)
    {
        var availableSet = available.ToHashSet(StringComparer.OrdinalIgnoreCase);

        string[] candidates;

        if (OperatingSystem.IsLinux())
        {
            candidates = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => ["linux-x64"],
                Architecture.Arm64 => ["linux-arm64"],
                _ => []
            };
        }
        else if (OperatingSystem.IsWindows())
        {
            candidates = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => ["win-x64"],
                Architecture.Arm64 => ["win-arm64"],
                _ => []
            };
        }
        else if (OperatingSystem.IsMacOS())
        {
            candidates = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => ["osx-x64"],
                Architecture.Arm64 => ["osx-arm64"],
                _ => []
            };
        }
        else
        {
            candidates = [];
        }

        return candidates.FirstOrDefault(availableSet.Contains)
            ?? throw new PlatformNotSupportedException(
                $"No supported engine RID for {RuntimeInformation.RuntimeIdentifier}. " +
                $"Available RIDs: {string.Join(", ", available)}");
    }

    private sealed class EngineVersionInfo
    {
        [JsonPropertyName("insecure")]
        public bool Insecure { get; set; }

        [JsonPropertyName("redirect")]
        public string? Redirect { get; set; }

        [JsonPropertyName("platforms")]
        public Dictionary<string, EngineBuildInfo> Platforms { get; set; } = new();
    }

    private sealed class EngineBuildInfo
    {
        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = "";

        [JsonPropertyName("sig")]
        public string Signature { get; set; } = "";
    }
}
