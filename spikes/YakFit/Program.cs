// YakFit: the P0c Yak2D fit spike. Runs the four offscreen cases on the requested backend, compares each readback with
// CpuReference and prints one PASS/FAIL line per case. Exit code 0 only when every case passed; 1 on any FAIL; 2 on a
// bad command line.
using YakFit;

if (!FitArguments.TryParse(args, out var api, out var error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(FitArguments.Usage);
    return 2;
}

var app = new FitApp(api);
Yak2D.Launcher.Run(app);
return app.ExitCode;
