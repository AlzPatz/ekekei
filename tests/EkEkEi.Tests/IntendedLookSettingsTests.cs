using System.Collections;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// The intended-look switch (P9): <see cref="IntendedLookSettings"/> from EKEKEI_INTENDED and --intended, the app's
/// <see cref="EkEkEiApp.IntendedLook"/> default and its F2 toggle in <see cref="EkEkEiApp.Update"/>, and the README row.
/// </summary>
public class IntendedLookSettingsTests
{
    [Fact]
    public void KeyAndFlag()
    {
        Assert.Equal("EKEKEI_INTENDED", IntendedLookSettings.Key);
        Assert.Equal("--intended", IntendedLookSettings.Flag);
    }

    [Fact]
    public void DefaultIsOff()
    {
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), Array.Empty<string>()).Enabled);
    }

    [Fact]
    public void Env_OnlyExactlyOneTurnsItOn()
    {
        Assert.True(IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = "1" }, Array.Empty<string>()).Enabled);
        Assert.True(IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = " 1 " }, Array.Empty<string>()).Enabled);
        foreach (var value in new[] { "", "0", "true", "yes", "01" })
        {
            Assert.False(
                IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = value }, Array.Empty<string>()).Enabled,
                value);
        }
    }

    [Fact]
    public void Args_OnlyExactFlagTurnsItOn()
    {
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "--intended" }).Enabled);
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "other", "--intended" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "--Intended" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "intended" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), Array.Empty<string>()).Enabled);
    }

    [Fact]
    public void App_DefaultOff_FlagOn()
    {
        // The checks don't set EKEKEI_INTENDED.
        Assert.False(new EkEkEiApp().IntendedLook);
        Assert.True(new EkEkEiApp(new[] { "--intended" }).IntendedLook);
    }

    [Fact]
    public void App_F2ReleaseFlipsTheLook_BothWays()
    {
        var app = new EkEkEiApp();
        app.OnStartup();

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false), 1f / 60f));
        Assert.False(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, f2Released: true), 1f / 60f));
        Assert.True(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false), 1f / 60f));
        Assert.True(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, f2Released: true), 1f / 60f));
        Assert.False(app.IntendedLook);
    }

    [Fact]
    public void Readme_DocumentsTheSwitch()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "README.md"));

        Assert.Contains("| `EKEKEI_INTENDED` |", readme);
        Assert.Contains("--intended", readme);
        Assert.Contains("F2", readme);
    }
}
