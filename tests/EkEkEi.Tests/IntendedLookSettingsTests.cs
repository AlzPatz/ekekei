using System.Collections;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// The intended-look switch (P9, default on per decision 75c34f6c): <see cref="IntendedLookSettings"/> from
/// EKEKEI_INTENDED, --shipped and --intended, the app's <see cref="EkEkEiApp.IntendedLook"/> default and its F2 toggle
/// in <see cref="EkEkEiApp.Update"/>.
/// </summary>
public class IntendedLookSettingsTests
{
    [Fact]
    public void KeyAndFlags()
    {
        Assert.Equal("EKEKEI_INTENDED", IntendedLookSettings.Key);
        Assert.Equal("--intended", IntendedLookSettings.Flag);
        Assert.Equal("--shipped", IntendedLookSettings.ShippedFlag);
    }

    [Fact]
    public void DefaultIsOn()
    {
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), Array.Empty<string>()).Enabled);
        Assert.True(new IntendedLookSettings().Enabled);
    }

    [Fact]
    public void Env_ZeroTurnsItOff_OneOrAnythingElseLeavesItOn()
    {
        Assert.False(IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = "0" }, Array.Empty<string>()).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = " 0 " }, Array.Empty<string>()).Enabled);
        foreach (var value in new[] { "1", " 1 ", "", "true", "yes", "01", "false" })
        {
            Assert.True(
                IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = value }, Array.Empty<string>()).Enabled,
                value);
        }
    }

    [Fact]
    public void Args_ShippedTurnsItOff_AndWinsOverEverything()
    {
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "--shipped" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "other", "--shipped" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable { ["EKEKEI_INTENDED"] = "1" }, new[] { "--shipped" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "--intended", "--shipped" }).Enabled);
        Assert.False(IntendedLookSettings.Parse(new Hashtable(), new[] { "--shipped", "--intended" }).Enabled);
        // Ordinal: other spellings are not the flag.
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "--Shipped" }).Enabled);
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "shipped" }).Enabled);
    }

    [Fact]
    public void Args_IntendedStillTurnsItOn()
    {
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "--intended" }).Enabled);
        Assert.True(IntendedLookSettings.Parse(new Hashtable(), new[] { "other", "--intended" }).Enabled);
    }

    [Fact]
    public void App_DefaultOn_ShippedOff()
    {
        // The checks don't set EKEKEI_INTENDED.
        Assert.True(new EkEkEiApp().IntendedLook);
        Assert.False(new EkEkEiApp(new[] { "--shipped" }).IntendedLook);
        Assert.True(new EkEkEiApp(new[] { "--intended" }).IntendedLook);
    }

    [Fact]
    public void App_F2ReleaseFlipsTheLook_BothWays()
    {
        var app = new EkEkEiApp();
        app.OnStartup();

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false), 1f / 60f));
        Assert.True(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, f2Released: true), 1f / 60f));
        Assert.False(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false), 1f / 60f));
        Assert.False(app.IntendedLook);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, f2Released: true), 1f / 60f));
        Assert.True(app.IntendedLook);
    }
}
