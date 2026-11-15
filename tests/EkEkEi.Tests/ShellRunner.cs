using System.Diagnostics;

namespace EkEkEi.Tests;

/// <summary>Runs a child process with captured output, a working folder, environment changes and a timeout (as runny's).</summary>
internal static class ShellRunner
{
    /// <summary>
    /// <paramref name="env"/> entries with a null value are removed from the child's environment; the others are set.
    /// On timeout the process tree is killed and the exit code is -1.
    /// </summary>
    public static (int ExitCode, string Stdout, string Stderr) Run(
        string file, string[] args, string workingDir, IDictionary<string, string?> env, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(file)
        {
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        foreach (var (key, value) in env)
        {
            if (value == null)
            {
                psi.Environment.Remove(key);
            }
            else
            {
                psi.Environment[key] = value;
            }
        }

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeout))
        {
            process.Kill(true);
            process.WaitForExit();
            return (-1, stdout.Result, stderr.Result + $"{Environment.NewLine}timed out after {timeout}");
        }

        // The no-argument wait also waits for the redirected streams to close.
        process.WaitForExit();
        return (process.ExitCode, stdout.Result, stderr.Result);
    }
}
