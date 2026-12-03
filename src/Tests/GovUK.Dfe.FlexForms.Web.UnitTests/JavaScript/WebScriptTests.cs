using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit.Abstractions;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.JavaScript;

/// <summary>
/// Runs each <c>*.test.js</c> in this folder with Node's built-in test runner. The tests load the Web's own scripts
/// into jsdom, which <c>npm ci</c> installs here from <c>package-lock.json</c> the first time, and again whenever
/// the lockfile changes.
/// </summary>
public class WebScriptTests(ITestOutputHelper output)
{
    private static readonly TimeSpan NpmTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TestFileTimeout = TimeSpan.FromMinutes(3);
    private static readonly SemaphoreSlim InstallLock = new(1, 1);
    private static bool _installed;

    public static TheoryData<string> TestFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(ScriptTestsDirectory(), "*.test.js").Order(StringComparer.Ordinal))
            data.Add(Path.GetFileName(file));
        return data;
    }

    [Theory]
    [MemberData(nameof(TestFiles))]
    public async Task Script_ShouldPassItsTests(string testFile)
    {
        var directory = ScriptTestsDirectory();

        var install = await EnsureDependenciesInstalledAsync(directory);
        if (install is null)
        {
            output.WriteLine("Node isn't installed, so the script tests didn't run.");
            return;
        }

        Assert.True(install.ExitCode == 0, $"Couldn't get Node and the npm packages ready:{Environment.NewLine}{install.Output}");

        var run = await RunAsync("node", ["--test", testFile], directory, TestFileTimeout);
        Assert.NotNull(run);
        output.WriteLine(run.Output);
        Assert.True(run.ExitCode == 0, run.Output);
    }

    /// <summary>
    /// Installs the test dependencies unless the installed copy matches the lockfile. Null when Node isn't
    /// installed outside CI; in CI a missing Node fails the test.
    /// </summary>
    private static async Task<ProcessResult?> EnsureDependenciesInstalledAsync(string directory)
    {
        await InstallLock.WaitAsync();
        try
        {
            // Node first: on Windows npm runs through cmd, which starts whether or not Node is installed.
            var node = await RunAsync("node", ["--version"], directory, TestFileTimeout, skipIfMissing: true);
            if (node is not { ExitCode: 0 })
                return node;

            if (_installed || IsInstalled(directory))
            {
                _installed = true;
                return node;
            }

            var result = await RunAsync(Npm, NpmArguments("ci", "--no-audit", "--no-fund", "--ignore-scripts"), directory, NpmTimeout);
            _installed = result is { ExitCode: 0 };
            return result;
        }
        finally
        {
            InstallLock.Release();
        }
    }

    // npm ci writes node_modules/.package-lock.json; it's older than package-lock.json once the lockfile changes.
    private static bool IsInstalled(string directory)
    {
        var installed = Path.Combine(directory, "node_modules", ".package-lock.json");
        var lockfile = Path.Combine(directory, "package-lock.json");
        return File.Exists(installed) && File.GetLastWriteTimeUtc(installed) >= File.GetLastWriteTimeUtc(lockfile);
    }

    // npm is a .cmd script on Windows, which Process.Start can't run without the shell.
    private static string Npm => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "cmd" : "npm";

    private static string[] NpmArguments(params string[] arguments) =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ["/c", "npm", .. arguments] : arguments;

    /// <summary>
    /// Runs <paramref name="fileName"/> and waits for it. Null, outside CI, when it can't be started and
    /// <paramref name="skipIfMissing"/> is set; otherwise not starting it throws, so a missing npm fails the tests.
    /// </summary>
    private static async Task<ProcessResult?> RunAsync(
        string fileName, string[] arguments, string directory, TimeSpan timeout, bool skipIfMissing = false)
    {
        Process process;
        try
        {
            process = Process.Start(new ProcessStartInfo(fileName, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = directory
            })!;
        }
        catch (Win32Exception) when (skipIfMissing && Environment.GetEnvironmentVariable("CI") is null)
        {
            return null;
        }

        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var cancellation = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new ProcessResult(-1, $"{fileName} {string.Join(' ', arguments)} took longer than {timeout}.{Environment.NewLine}{await stdout}{await stderr}");
            }

            return new ProcessResult(process.ExitCode, await stdout + await stderr);
        }
    }

    private static string ScriptTestsDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "JavaScript");
            if (File.Exists(Path.Combine(candidate, "package.json")))
                return candidate;
        }

        throw new DirectoryNotFoundException($"Couldn't find JavaScript/package.json above {AppContext.BaseDirectory}");
    }

    private sealed record ProcessResult(int ExitCode, string Output);
}
