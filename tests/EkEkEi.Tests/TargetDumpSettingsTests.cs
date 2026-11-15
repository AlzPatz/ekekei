using System.Collections;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>EKEKEI_DUMP_TARGETS=&lt;dir&gt; parsing (<see cref="TargetDumpSettings"/>).</summary>
public class TargetDumpSettingsTests
{
    [Fact]
    public void Key_IsEkekeiDumpTargets()
    {
        Assert.Equal("EKEKEI_DUMP_TARGETS", TargetDumpSettings.DirKey);
    }

    [Fact]
    public void Directory_IsTheValue()
    {
        var s = TargetDumpSettings.Parse(new Hashtable { ["EKEKEI_DUMP_TARGETS"] = "/tmp/dumps" });

        Assert.True(s.Enabled);
        Assert.Equal("/tmp/dumps", s.Directory);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UnsetOrBlank_IsOff(string? value)
    {
        var env = new Hashtable();
        if (value is not null)
        {
            env["EKEKEI_DUMP_TARGETS"] = value;
        }

        var s = TargetDumpSettings.Parse(env);

        Assert.False(s.Enabled);
        Assert.Null(s.Directory);
    }

    [Fact]
    public void OtherSwitches_DoNotTurnItOn()
    {
        var s = TargetDumpSettings.Parse(new Hashtable
        {
            ["EKEKEI_SHOT_DIR"] = "/tmp/shots",
            ["EKEKEI_SHOT_TICKS"] = "95",
        });

        Assert.False(s.Enabled);
    }
}
