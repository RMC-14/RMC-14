using System.IO.Compression;

namespace Content.ReplayAnalyzer;

internal static class ReplayMetadata
{
    public static Dictionary<string, string> Read(string replayPath)
    {
        using var zip = ZipFile.OpenRead(replayPath);
        var entry = zip.GetEntry("_replay/replay.yml") ?? throw new InvalidDataException("Replay archive is missing _replay/replay.yml.");

        var result = new Dictionary<string, string>();

        using var reader = new StreamReader(entry.Open());
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(':', 2);
            if (parts.Length == 2)
                result[parts[0].Trim()] = parts[1].Trim().Trim('"', '\'');
        }

        return result;
    }
}
