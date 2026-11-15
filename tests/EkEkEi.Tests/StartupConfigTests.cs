using Yak2D;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

public class StartupConfigTests
{
    [Fact]
    public void Config_IsAFixed60HzResizable800x800Window()
    {
        var c = EkEkEiApp.CreateStartupConfig(CaptureSettings.Disabled);

        Assert.Equal(UpdatePeriod.Fixed, c.UpdatePeriodType);
        Assert.Equal(1f / 60f, c.FixedOrSmallestUpdateTimeStepInSeconds);
        Assert.Equal(800, (int)c.WindowWidth);
        Assert.Equal(800, (int)c.WindowHeight);
        Assert.True(c.WindowIsResizable);
        Assert.Equal("EkEkEi", c.WindowTitle);
        Assert.Equal("assets", c.TextureFolderRootName);
        Assert.Equal("assets/fonts", c.FontFolder);
        Assert.True(c.SyncToVerticalBlank);
    }

    [Fact]
    public void Config_TurnsVsyncOff_WhileCapturing()
    {
        var c = EkEkEiApp.CreateStartupConfig(new CaptureSettings { Enabled = true, Directory = "/tmp/x", Ticks = [1] });

        Assert.False(c.SyncToVerticalBlank);
    }
}
