// yak2d resolves StartupConfig.TextureFolderRootName and FontFolder against the current directory,
// so make that the output folder (where the csproj links assets/) before anything else runs.
// The folders stay relative: yak2d does path.Replace(".", "/") on File font paths, which would mangle "net10.0".
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

Yak2D.Launcher.Run(new EkEkEi.EkEkEiApp(args));
