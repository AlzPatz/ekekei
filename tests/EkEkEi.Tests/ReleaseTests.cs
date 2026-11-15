using System.Diagnostics;
using System.Text.Json;

namespace EkEkEi.Tests;

/// <summary>
/// Runs <c>bash packaging/publish.sh &lt;temp outdir&gt;</c> twice for <see cref="ReleaseTests"/>, from a working folder
/// that is not the repo, and keeps the second run's result (adapted from runny's PublishedRelease). Every temp folder is
/// deleted on dispose.
/// </summary>
public sealed class PublishedRelease : IDisposable
{
    private readonly List<DirectoryInfo> _temps = [];

    public PublishedRelease()
    {
        Repo = RepoRoot.Find();
        OutDir = NewTempDir("ekekei-release-");
        var cwd = NewTempDir("ekekei-release-cwd-");

        // The test host may inherit the outer dotnet's MSBuild location variables; the child dotnet sets its own.
        var env = new Dictionary<string, string?>
        {
            ["MSBuildExtensionsPath"] = null,
            ["MSBuildSDKsPath"] = null,
            ["MSBUILD_EXE_PATH"] = null,
        };

        // Published twice into the same folder: the second run must accept and empty the first run's release.
        var first = ShellRunner.Run(
            "bash",
            [Path.Combine(Repo, "packaging", "publish.sh"), OutDir],
            cwd,
            env,
            TimeSpan.FromMinutes(5));
        FirstExitCode = first.ExitCode;
        FirstStderr = first.Stderr;

        var result = ShellRunner.Run(
            "bash",
            [Path.Combine(Repo, "packaging", "publish.sh"), OutDir],
            cwd,
            env,
            TimeSpan.FromMinutes(5));
        ExitCode = result.ExitCode;
        Stdout = result.Stdout;
        Stderr = result.Stderr;
    }

    public string Repo { get; }
    public string OutDir { get; }
    public int FirstExitCode { get; }
    public string FirstStderr { get; }

    /// <summary>The second publish run's result; the release tests read its output.</summary>
    public int ExitCode { get; }
    public string Stdout { get; }
    public string Stderr { get; }

    public string NewTempDir(string prefix)
    {
        var dir = Directory.CreateTempSubdirectory(prefix);
        _temps.Add(dir);
        return dir.FullName;
    }

    public string InOut(string relative) =>
        Path.Combine(OutDir, relative.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose()
    {
        foreach (var dir in _temps)
        {
            try
            {
                dir.Delete(true);
            }
            catch (DirectoryNotFoundException)
            {
            }
        }
    }
}

/// <summary>The Linux release (P10): publish output, launcher and menu entry.</summary>
public class ReleaseTests(PublishedRelease release) : IClassFixture<PublishedRelease>
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(30);

    private static readonly string[] ExpectedAssets =
    [
        "data/test_03.ekl",
        "fonts/minstrel_28.fnt",
        "fonts/minstrel_28_0.png",
        "textures/system/noise.png",
        "textures/system/shock.png",
    ];

    private void AssertPublished() =>
        Assert.True(
            release.ExitCode == 0,
            $"publish.sh exit {release.ExitCode}{Environment.NewLine}stdout:{Environment.NewLine}{release.Stdout}" +
            $"{Environment.NewLine}stderr:{Environment.NewLine}{release.Stderr}");

    private void AssertFile(string relative)
    {
        var path = release.InOut(relative);
        Assert.True(File.Exists(path), $"missing {path}");
    }

    private static string[] Lines(string text) =>
        text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

    [Fact]
    public void PublishSucceeds()
    {
        AssertPublished();
        Assert.Equal($"published {release.OutDir}", Lines(release.Stdout)[^1]);
    }

    [Fact]
    public void PublishTwice_BothSucceed_MarkerWritten()
    {
        Assert.True(release.FirstExitCode == 0, $"first publish.sh exit {release.FirstExitCode}; stderr: {release.FirstStderr}");
        AssertPublished();
        AssertFile(".ekekei-release");
    }

    [Fact]
    public void Publish_RefusesForeignFolder_Exit2_KeepsFiles()
    {
        var foreign = release.NewTempDir("ekekei-foreign-");
        Directory.CreateDirectory(Path.Combine(foreign, "sub"));
        var files = new[] { Path.Combine(foreign, "keep.txt"), Path.Combine(foreign, "sub", "nested.txt") };
        foreach (var f in files)
        {
            File.WriteAllText(f, "keep");
        }

        var cwd = release.NewTempDir("ekekei-foreign-cwd-");
        var r = ShellRunner.Run(
            "bash",
            [Path.Combine(release.Repo, "packaging", "publish.sh"), foreign],
            cwd,
            new Dictionary<string, string?>(),
            ShortTimeout);

        Assert.True(r.ExitCode == 2, $"exit {r.ExitCode}; stdout: {r.Stdout}; stderr: {r.Stderr}");
        Assert.Contains($"refusing to empty {foreign}: not an ekekei release folder", r.Stderr);
        foreach (var f in files)
        {
            Assert.True(File.Exists(f), $"{f} was deleted");
        }

        Assert.Equal(
            new[] { "keep.txt", "sub" },
            Directory.GetFileSystemEntries(foreign).Select(e => Path.GetFileName(e)).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void PublishScript_IsFrameworkDependent()
    {
        var text = File.ReadAllText(Path.Combine(release.Repo, "packaging", "publish.sh"));
        var publishLine = Assert.Single(Lines(text), l => l.StartsWith("dotnet publish ", StringComparison.Ordinal));

        Assert.Contains("\"$repo/src/EkEkEi/EkEkEi.csproj\"", publishLine);
        Assert.Contains(" -c Release ", publishLine);
        Assert.DoesNotContain(" -r ", publishLine);
        Assert.DoesNotContain("--runtime", publishLine);
        Assert.DoesNotContain("RuntimeIdentifier", publishLine);
        Assert.DoesNotContain("--self-contained", publishLine);
    }

    [Fact]
    public void OutputHoldsRuntimeFiles()
    {
        AssertPublished();
        AssertFile("EkEkEi.dll");
        AssertFile("EkEkEi.deps.json");
        AssertFile("EkEkEi.runtimeconfig.json");

        using var doc = JsonDocument.Parse(File.ReadAllText(release.InOut("EkEkEi.runtimeconfig.json")));
        var options = doc.RootElement.GetProperty("runtimeOptions");
        var frameworks = new List<JsonElement>();
        if (options.TryGetProperty("framework", out var single))
        {
            frameworks.Add(single);
        }

        if (options.TryGetProperty("frameworks", out var many))
        {
            frameworks.AddRange(many.EnumerateArray());
        }

        Assert.Contains(
            frameworks,
            f => f.GetProperty("name").GetString() == "Microsoft.NETCore.App"
                 && (f.GetProperty("version").GetString() ?? "").StartsWith("10.0", StringComparison.Ordinal));
    }

    [Fact]
    public void OutputAssets_AreExactlyTheFiveGameFiles()
    {
        AssertPublished();
        var root = release.InOut("assets");
        Assert.True(Directory.Exists(root), root);

        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedAssets, files);
    }

    [Fact]
    public void NoGameFilesOutsideAssets_ExceptTheIcon_AndNoAudioLibrary()
    {
        AssertPublished();
        var assets = release.InOut("assets") + Path.DirectorySeparatorChar;
        var extensions = new[] { ".png", ".ekl", ".fnt", ".wav" };
        var all = Directory.GetFiles(release.OutDir, "*", SearchOption.AllDirectories);

        var stray = all
            .Where(f => !f.StartsWith(assets, StringComparison.Ordinal))
            .Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Select(f => Path.GetRelativePath(release.OutDir, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(f => f != "ekekei.png")
            .ToList();
        Assert.Empty(stray);

        var audio = all.Where(f => Path.GetFileName(f).Contains("miniaudio", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Empty(audio);
    }

    [Fact]
    public void OnlyLinuxRuntimes()
    {
        AssertPublished();
        var runtimes = release.InOut("runtimes");
        if (!Directory.Exists(runtimes))
        {
            return;
        }

        var others = Directory.GetDirectories(runtimes)
            .Select(d => Path.GetFileName(d))
            .Where(name => !name.StartsWith("linux-", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(others);
    }

    [Fact]
    public void ReleaseExtras()
    {
        AssertPublished();
        foreach (var script in new[] { "ekekei", "install-desktop.sh" })
        {
            AssertFile(script);
            Assert.True(
                File.GetUnixFileMode(release.InOut(script)).HasFlag(UnixFileMode.UserExecute),
                $"{script} is not executable");
        }

        AssertFile("ekekei.desktop.in");
        AssertFile("ekekei.png");

        // The placeholder icon is the legacy splash image, linked by the csproj and copied unchanged.
        Assert.Equal(
            File.ReadAllBytes(Path.Combine(
                release.Repo, "legacy", "altplayground.xyz", "assets", "textures", "system", "pixelpeasantsplash.png")),
            File.ReadAllBytes(release.InOut("ekekei.png")));
    }

    [Fact]
    public void NoToolOrTestAssemblies()
    {
        AssertPublished();
        var unwanted = Directory.GetFiles(release.OutDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetFileName(f))
            .Where(name => name.Contains("Tests", StringComparison.Ordinal)
                           || name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(unwanted);
    }

    [Fact]
    public void DllVersionAndProduct()
    {
        AssertPublished();
        var info = FileVersionInfo.GetVersionInfo(release.InOut("EkEkEi.dll"));
        Assert.True(
            (info.ProductVersion ?? "").StartsWith("1.0.0", StringComparison.Ordinal)
            || (info.FileVersion ?? "").StartsWith("1.0.0", StringComparison.Ordinal),
            $"ProductVersion '{info.ProductVersion}', FileVersion '{info.FileVersion}'");
        Assert.Equal("EkEkEi", info.ProductName);
    }

    /// <summary>The first folder on this test's PATH holding an executable <c>readlink</c>.</summary>
    private static string ReadlinkFolder()
    {
        var folder = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(d =>
            {
                var candidate = Path.Combine(d, "readlink");
                return File.Exists(candidate)
                       && File.GetUnixFileMode(candidate).HasFlag(UnixFileMode.UserExecute);
            });
        Assert.NotNull(folder);
        return folder!;
    }

    [Fact]
    public void Launcher_RunsDotnetWithDllAndArgs()
    {
        AssertPublished();

        // A fake dotnet that prints its arguments, one per line.
        var fakeDir = release.NewTempDir("ekekei-fake-dotnet-");
        var fakeDotnet = Path.Combine(fakeDir, "dotnet");
        File.WriteAllText(fakeDotnet, "#!/bin/sh\nprintf '%s\\n' \"$@\"\n");
        File.SetUnixFileMode(fakeDotnet, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // The launcher is run through a symlink in another folder, from a third working folder.
        var linkDir = release.NewTempDir("ekekei-link-");
        var link = Path.Combine(linkDir, "ekekei");
        File.CreateSymbolicLink(link, release.InOut("ekekei"));
        var cwd = release.NewTempDir("ekekei-launch-cwd-");

        // The fake folder comes first; the launcher's only external command is readlink.
        var path = fakeDir + Path.PathSeparator + ReadlinkFolder();
        var r = ShellRunner.Run(
            link, ["--alpha", "beta gamma"], cwd, new Dictionary<string, string?> { ["PATH"] = path }, ShortTimeout);

        Assert.True(r.ExitCode == 0, $"exit {r.ExitCode}; stderr: {r.Stderr}");
        Assert.Equal(
            new[] { Path.Combine(release.OutDir, "EkEkEi.dll"), "--alpha", "beta gamma" },
            Lines(r.Stdout));
    }

    [Fact]
    public void Launcher_WithoutDotnet_Exit1()
    {
        AssertPublished();
        var emptyPath = release.NewTempDir("ekekei-empty-path-");
        var cwd = release.NewTempDir("ekekei-launch-cwd-");

        var r = ShellRunner.Run(
            release.InOut("ekekei"),
            [],
            cwd,
            new Dictionary<string, string?> { ["PATH"] = emptyPath },
            ShortTimeout);

        Assert.Equal(1, r.ExitCode);
        Assert.Contains("dotnet-runtime-10.0", r.Stderr);
    }

    [Fact]
    public void InstallDesktop_WritesAndUninstalls()
    {
        AssertPublished();
        var data = release.NewTempDir("ekekei-xdg-data-");
        var cwd = release.NewTempDir("ekekei-install-cwd-");
        var env = new Dictionary<string, string?> { ["XDG_DATA_HOME"] = data };
        var script = release.InOut("install-desktop.sh");
        var apps = Path.Combine(data, "applications");
        var entry = Path.Combine(apps, "ekekei.desktop");

        var r = ShellRunner.Run("bash", [script], cwd, env, ShortTimeout);
        Assert.True(r.ExitCode == 0, $"exit {r.ExitCode}; stderr: {r.Stderr}");
        Assert.True(File.Exists(entry), $"missing {entry}");
        Assert.Contains(entry, r.Stdout);

        var text = File.ReadAllText(entry);
        Assert.DoesNotContain("@APPDIR@", text);
        Assert.DoesNotContain("@APPDIR_EXEC@", text);
        var lines = Lines(text);
        foreach (var expected in new[]
                 {
                     "[Desktop Entry]",
                     "Type=Application",
                     "Version=1.5",
                     "Name=EkEkEi",
                     "Comment=Pixel Peasant - Concept - 2015",
                     "Terminal=false",
                     "Categories=Game;",
                 })
        {
            Assert.Contains(expected, lines);
        }

        AssertExecAndIcon(lines, release.OutDir, ExecEscape(release.OutDir));

        r = ShellRunner.Run("bash", [script, "--uninstall"], cwd, env, ShortTimeout);
        Assert.True(r.ExitCode == 0, $"exit {r.ExitCode}; stderr: {r.Stderr}");
        Assert.False(File.Exists(entry), $"{entry} still there");
        Assert.Empty(Directory.GetFileSystemEntries(apps));
    }

    /// <summary>
    /// Desktop Entry spec escaping of a path inside a quoted Exec argument: \ " ` $ get a backslash, then % is doubled.
    /// Used for temp parents (normally plain); the odd folder names below spell their expected form out literally.
    /// </summary>
    private static string ExecEscape(string path) =>
        path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%");

    private static void AssertExecAndIcon(string[] lines, string dir, string execDir)
    {
        var exec = Assert.Single(lines, l => l.StartsWith("Exec=", StringComparison.Ordinal));
        Assert.Equal($"Exec=\"{execDir}/ekekei\"", exec);
        Assert.True(File.Exists(Path.Combine(dir, "ekekei")), $"{dir}/ekekei does not exist");

        var icon = Assert.Single(lines, l => l.StartsWith("Icon=", StringComparison.Ordinal));
        Assert.Equal($"Icon={dir}/ekekei.png", icon);
        Assert.True(File.Exists(icon["Icon=".Length..]), $"{icon} does not exist");
    }

    [Fact]
    public void InstallDesktop_OddFolderName_ExecQuotedAndEscaped_IconRaw()
    {
        AssertPublished();

        // A release folder whose name holds a space, %, $, ", ` and \.
        const string leaf = "my games 100% $HOME \"q\" `b` \\s";
        const string leafExec = "my games 100%% \\$HOME \\\"q\\\" \\`b\\` \\\\s";
        var parent = release.NewTempDir("ekekei-odd-");
        var dir = Path.Combine(parent, leaf);
        Directory.CreateDirectory(dir);
        foreach (var name in new[] { "install-desktop.sh", "ekekei.desktop.in", "ekekei", "ekekei.png" })
        {
            File.Copy(release.InOut(name), Path.Combine(dir, name));
        }

        var data = release.NewTempDir("ekekei-xdg-data-");
        var cwd = release.NewTempDir("ekekei-install-cwd-");
        var env = new Dictionary<string, string?> { ["XDG_DATA_HOME"] = data };
        var entry = Path.Combine(data, "applications", "ekekei.desktop");

        var r = ShellRunner.Run("bash", [Path.Combine(dir, "install-desktop.sh")], cwd, env, ShortTimeout);
        Assert.True(r.ExitCode == 0, $"exit {r.ExitCode}; stderr: {r.Stderr}");
        Assert.True(File.Exists(entry), $"missing {entry}");

        var lines = Lines(File.ReadAllText(entry));
        AssertExecAndIcon(lines, dir, $"{ExecEscape(parent)}/{leafExec}");
    }
}
