using System.Buffers.Binary;
using System.Net;
using System.Text;
using Org.BouncyCastle.Crypto.Digests;
using ZstdSharp;

namespace Content.ReplayAnalyzer;

internal sealed class ContentBuildDownloader : IDisposable
{
    private const int ProtocolVersion = 1;
    private const int BatchSize = 128;
    private const string ManifestHeader = "Robust Content Manifest 1";
    private static readonly string CacheRoot = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Content.ReplayAnalyzer")),
        "cache",
        "content"
    );

    private readonly HttpClient _http = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
    });

    private readonly record struct ManifestEntry(string Hash, string Path, int Index);

    public async Task<string> DownloadAssembliesAsync(
        string forkId,
        string version,
        string? expectedManifestHash = null,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = $"https://cdn.rouny-ss14.com/fork/{Uri.EscapeDataString(forkId)}/version/{Uri.EscapeDataString(version)}";
        var manifestUrl = $"{baseUrl}/manifest";
        var downloadUrl = $"{baseUrl}/download";

        var root = Path.Combine(CacheRoot, forkId, version);
        var blobDirectory = Path.Combine(root, "blobs");
        var assemblyDirectory = Path.Combine(root, "files");

        Directory.CreateDirectory(blobDirectory);
        Directory.CreateDirectory(assemblyDirectory);

        Console.WriteLine($"Downloading content manifest: {manifestUrl}");

        var manifestBytes = await _http.GetByteArrayAsync(manifestUrl, cancellationToken);
        var manifestHash = Hash(manifestBytes);

        if (expectedManifestHash != null && !manifestHash.Equals(expectedManifestHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Manifest hash mismatch. Expected {expectedManifestHash}, got {manifestHash}.");
        }

        Console.WriteLine($"Manifest hash: {manifestHash}");

        var entries = ParseManifest(manifestBytes)
            .Where(e => e.Path.StartsWith("Assemblies/", StringComparison.OrdinalIgnoreCase) &&
                        e.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Console.WriteLine($"Found {entries.Length} assembly DLLs.");

        var missing = entries.Where(e => !IsValidBlob(Path.Combine(blobDirectory, e.Hash), e.Hash)).ToArray();

        Console.WriteLine($"Missing {missing.Length} assembly blobs.");

        if (missing.Length > 0)
            await DownloadBlobsAsync(downloadUrl, missing, blobDirectory, cancellationToken);

        foreach (var entry in entries)
        {
            var source = Path.Combine(blobDirectory, entry.Hash);
            var destination = SafeCombine(assemblyDirectory, entry.Path);

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }

        return assemblyDirectory;
    }

    private async Task DownloadBlobsAsync(
        string downloadUrl,
        ManifestEntry[] missing,
        string blobDirectory,
        CancellationToken cancellationToken)
    {
        using (var options = new HttpRequestMessage(HttpMethod.Options, downloadUrl))
        using (var response = await _http.SendAsync(options, cancellationToken))
        {
            response.EnsureSuccessStatusCode();

            var min = GetHeader(response, "X-Robust-Download-Min-Protocol");
            var max = GetHeader(response, "X-Robust-Download-Max-Protocol");

            if (!int.TryParse(min, out var minVersion) || !int.TryParse(max, out var maxVersion) || ProtocolVersion < minVersion || ProtocolVersion > maxVersion)
            {
                throw new NotSupportedException($"CDN does not support download protocol {ProtocolVersion}. " + $"Supported range: {min ?? "?"}-{max ?? "?"}.");
            }
        }

        for (var offset = 0; offset < missing.Length; offset += BatchSize)
        {
            var batch = missing.Skip(offset).Take(BatchSize).ToArray();
            Console.WriteLine($"Downloading {offset + batch.Length} assembly blobs...");

            using var body = new MemoryStream(batch.Length * sizeof(int));

            foreach (var entry in batch)
            {
                var index = new byte[sizeof(int)];
                BinaryPrimitives.WriteInt32LittleEndian(index, entry.Index);
                body.Write(index);
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, downloadUrl)
            {
                Content = new ByteArrayContent(body.ToArray()),
            };

            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            request.Headers.Add("X-Robust-Download-Protocol", ProtocolVersion.ToString());

            using var response = await _http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken
            );

            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

            var flags = reader.ReadInt32();
            var precompressed = (flags & 1) != 0;

            if ((flags & ~1) != 0)
                throw new InvalidDataException($"Unknown download stream flags: 0x{flags:X8}.");

            foreach (var entry in batch)
            {
                var uncompressedSize = reader.ReadInt32();
                if (uncompressedSize < 0 || uncompressedSize > 512 * 1024 * 1024)
                    throw new InvalidDataException($"Invalid blob size: {uncompressedSize}.");

                var compressedSize = precompressed ? reader.ReadInt32() : 0;
                if (compressedSize < 0 || compressedSize > 512 * 1024 * 1024)
                    throw new InvalidDataException($"Invalid compressed blob size: {compressedSize}.");

                var storedSize = precompressed && compressedSize != 0
                    ? compressedSize
                    : uncompressedSize;

                var bytes = ReadExactly(reader, storedSize);

                byte[] uncompressed;
                if (precompressed && compressedSize != 0)
                {
                    using var decompressor = new Decompressor();
                    uncompressed = decompressor.Unwrap(bytes).ToArray();
                }
                else
                {
                    uncompressed = bytes;
                }

                if (uncompressed.Length != uncompressedSize)
                    throw new InvalidDataException(
                        $"Size mismatch for {entry.Path}: expected {uncompressedSize}, got {uncompressed.Length}.");

                var actualHash = Hash(uncompressed);
                if (!actualHash.Equals(entry.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(
                        $"Blob hash mismatch for {entry.Path}: expected {entry.Hash}, got {actualHash}.");

                await File.WriteAllBytesAsync(
                    Path.Combine(blobDirectory, entry.Hash),
                    uncompressed,
                    cancellationToken);
            }
        }
    }

    private static ManifestEntry[] ParseManifest(byte[] bytes)
    {
        var text = new UTF8Encoding(false, true).GetString(bytes);
        var lines = text.Split('\n');

        if (lines.Length == 0 || lines[0] != ManifestHeader)
            throw new InvalidDataException("Unrecognized content manifest header.");

        var entries = new List<ManifestEntry>();
        string? previousPath = null;

        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Length == 0)
                continue;

            var separator = line.IndexOf(' ');
            if (separator != 64)
                throw new InvalidDataException($"Invalid manifest entry: {line}");

            var hash = line[..separator];
            var path = line[(separator + 1)..];

            if (hash.Any(c => !Uri.IsHexDigit(c)) || path.Length == 0)
                throw new InvalidDataException($"Invalid manifest entry: {line}");

            if (previousPath != null &&
                string.CompareOrdinal(previousPath, path) > 0)
            {
                throw new InvalidDataException("Manifest entries are not sorted by path.");
            }

            previousPath = path;
            entries.Add(new ManifestEntry(hash, path, entries.Count));
        }

        return entries.ToArray();
    }

    private static string Hash(ReadOnlySpan<byte> bytes)
    {
        var digest = new Blake2bDigest(256);
        var input = bytes.ToArray();
        digest.BlockUpdate(input, 0, input.Length);

        var result = new byte[32];
        digest.DoFinal(result, 0);
        return Convert.ToHexString(result);
    }

    private static bool IsValidBlob(string path, string expectedHash)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            using var stream = File.OpenRead(path);
            return Hash(stream).Equals(expectedHash, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string Hash(Stream stream)
    {
        var digest = new Blake2bDigest(256);
        var buffer = new byte[64 * 1024];

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            digest.BlockUpdate(buffer, 0, read);

        var result = new byte[32];
        digest.DoFinal(result, 0);
        return Convert.ToHexString(result);
    }

    private static byte[] ReadExactly(BinaryReader reader, int count)
    {
        var result = reader.ReadBytes(count);
        if (result.Length != count)
            throw new EndOfStreamException("Unexpected end of CDN download stream.");

        return result;
    }

    private static string? GetHeader(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values))
            return values.FirstOrDefault();

        if (response.Content.Headers.TryGetValues(name, out values))
            return values.FirstOrDefault();

        return null;
    }

    private static string SafeCombine(string root, string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(root, normalized));
        var fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(fullRoot, StringComparison.Ordinal))
            throw new InvalidDataException($"Unsafe manifest path: {relativePath}");

        return fullPath;
    }

    public void Dispose() => _http.Dispose();
}
