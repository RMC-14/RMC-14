using Content.ReplayAnalyzer;
using System.Diagnostics;
using System.Security.Cryptography;

if (args.Length == 0)
{
    Console.WriteLine("usage: <replay.zip> [--db file] [--interval seconds] [--force] [--no-raw | --all-components] [--ignore-hash]");
    return 1;
}

var replayPath = Path.GetFullPath(args[0]);
var metadata = ReplayMetadata.Read(replayPath);
var engine = metadata["engineVersion"];
var fork = metadata["buildForkId"];
var commit = metadata["buildForkVersion"];
Console.WriteLine($"Replay: engine {engine}, fork {fork}, commit {commit}");

var project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Content.ReplayAnalyzer"));
var workerProject = Path.Combine(project, "Worker", "Content.ReplayAnalyzer.Worker.csproj");
var runtime = Path.Combine(project, "cache", "workers", engine, fork, commit);

await PrepareWorker();

var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
start.ArgumentList.Add(Path.Combine(runtime, "Robust.Benchmarks.dll"));
start.ArgumentList.Add(replayPath);
foreach (var arg in args.Skip(1))
    start.ArgumentList.Add(arg);

using var worker = Process.Start(start) ?? throw new InvalidOperationException("Failed to start replay worker.");
await worker.WaitForExitAsync();
return worker.ExitCode;

// does nothing if worker was already built for the same source
async Task PrepareWorker()
{
    var sources = Directory.GetFiles(Path.GetDirectoryName(workerProject)!)
        .Where(f => f.EndsWith(".cs") || f.EndsWith(".csproj"))
        .Order(StringComparer.Ordinal)
        .SelectMany(File.ReadAllBytes)
        .ToArray();
    var stamp = Convert.ToHexString(SHA256.HashData(sources));
    var stampFile = Path.Combine(runtime, ".built");
    if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp)
        return;

    Directory.CreateDirectory(runtime);
    File.Delete(stampFile);

    var engineFiles = await EngineBuildManager.EnsureInstalledForReplayAsync(replayPath);
    using var downloader = new ContentBuildDownloader();
    var contentFiles = await downloader.DownloadAssembliesAsync(fork, commit);

    var output = Path.Combine(runtime, "build");
    if (Directory.Exists(output))
        Directory.Delete(output, recursive: true);
    Directory.CreateDirectory(output);

    await BuildWorker(output, engineFiles, contentFiles);

    CopyFiles(output, runtime, "*", flatten: false);
    CopyFiles(engineFiles, runtime, "*.dll", flatten: true);
    CopyFiles(contentFiles, runtime, "*.dll", flatten: true);

    File.WriteAllText(stampFile, stamp);
}

async Task BuildWorker(string output, string engineFiles, string contentFiles)
{
    var build = new ProcessStartInfo("dotnet") { UseShellExecute = false };
    string[] arguments =
    {
        "build", workerProject,
        "-c", "Release",
        $"-p:ReplayEngineDirectory={engineFiles}",
        $"-p:ReplayContentDirectory={contentFiles}",
        $"-p:WorkerOutputPath={output}/",
    };
    foreach (var argument in arguments)
        build.ArgumentList.Add(argument);

    using var process = Process.Start(build) ?? throw new InvalidOperationException("Failed to build replay worker.");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"Worker build failed with exit code {process.ExitCode}.");
}

static void CopyFiles(string source, string destination, string pattern, bool flatten)
{
    foreach (var file in Directory.GetFiles(source, pattern, SearchOption.AllDirectories))
    {
        var relative = flatten ? Path.GetFileName(file) : Path.GetRelativePath(source, file);
        var target = Path.Combine(destination, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, overwrite: true);
    }
}
