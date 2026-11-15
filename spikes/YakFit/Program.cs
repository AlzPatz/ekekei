// YakFit: the P0c Yak2D fit spike. Runs the four offscreen cases on the requested backend, compares each readback with
// CpuReference and prints one PASS/FAIL line per case, with its worst pixel and its mismatched-pixel count and
// percentage. Exit code 0 only when every counted case passed; 1 on any counted FAIL; 2 on a bad command line. The
// CASE 1 draw-stage line is informational and never affects RESULT or the exit code.
// Command line: --backend gl|vulkan [--dump-diff <dir>], in either order. With --dump-diff, each case's actual readback
// and diff mask are written to <dir> as PNGs.
using YakFit;

if (!FitArguments.TryParse(args, out var api, out var dumpDiffDir, out var error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(FitArguments.Usage);
    return 2;
}

var app = new FitApp(api, dumpDiffDir);
Yak2D.Launcher.Run(app);
return app.ExitCode;
