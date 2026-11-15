using System.Text.RegularExpressions;
using Yak2D;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

/// <summary>
/// <see cref="EkEkEiApp.NextDisplayState"/> (adapted from runny's RunnyApp.NextDisplayState, F11 only): F11 toggles
/// borderless fullscreen, check runs change nothing, exclusive fullscreen is never chosen; and its wiring into
/// <see cref="EkEkEiApp.Update"/>.
/// </summary>
public class WindowStateTests
{
    [Fact]
    public void F11_TogglesNormalAndBorderless()
    {
        Assert.Equal(DisplayState.BorderlessFullScreen, EkEkEiApp.NextDisplayState(DisplayState.Normal, true, false));
        Assert.Equal(DisplayState.Normal, EkEkEiApp.NextDisplayState(DisplayState.BorderlessFullScreen, true, false));
    }

    [Fact]
    public void NoF11_DoesNothing()
    {
        Assert.Null(EkEkEiApp.NextDisplayState(DisplayState.Normal, false, false));
        Assert.Null(EkEkEiApp.NextDisplayState(DisplayState.BorderlessFullScreen, false, false));
    }

    [Fact]
    public void CheckMode_DoesNothing()
    {
        Assert.Null(EkEkEiApp.NextDisplayState(DisplayState.Normal, true, true));
        Assert.Null(EkEkEiApp.NextDisplayState(DisplayState.BorderlessFullScreen, true, true));
    }

    [Fact]
    public void EveryInputCombination_ExclusiveFullscreenIsNeverChosen()
    {
        foreach (var current in Enum.GetValues<DisplayState>())
        {
            foreach (var f11 in new[] { false, true })
            {
                foreach (var check in new[] { false, true })
                {
                    var result = EkEkEiApp.NextDisplayState(current, f11, check);
                    Assert.NotEqual(DisplayState.FullScreen, result);
                    if (check || !f11)
                    {
                        Assert.Null(result);
                    }
                    else
                    {
                        Assert.True(
                            result == DisplayState.Normal || result == DisplayState.BorderlessFullScreen,
                            $"{current}: {result}");
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(DisplayState.Normal, DisplayState.BorderlessFullScreen)]
    [InlineData(DisplayState.BorderlessFullScreen, DisplayState.Normal)]
    public void AppUpdate_F11Released_SetsTheToggledDisplayState(DisplayState current, DisplayState expected)
    {
        var app = new EkEkEiApp();
        app.OnStartup();
        var display = RecordingDisplay.Create(current);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, f11Released: true, display: display), 1f / 60f));

        var recorded = ((RecordingDisplay)(object)display).SetStates;
        if (WindowSettings.FromEnvironment().CheckMode)
        {
            // The test host itself runs as a check run (an EKEKEI_SHOT_*/INPUT/AUTOCLICK variable is set): F11 is off.
            Assert.Empty(recorded);
        }
        else
        {
            Assert.Equal(new[] { expected }, recorded);
        }
    }

    [Fact]
    public void AppUpdate_WithoutF11_LeavesTheDisplayAlone()
    {
        var app = new EkEkEiApp();
        app.OnStartup();
        var display = RecordingDisplay.Create(DisplayState.Normal);

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, display: display), 1f / 60f));

        Assert.Empty(((RecordingDisplay)(object)display).SetStates);
    }

    [Fact]
    public void AppSource_NeverNamesExclusiveFullscreen()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot.Find(), "src", "EkEkEi", "EkEkEiApp.cs"));

        Assert.False(Regex.IsMatch(text, @"DisplayState\.FullScreen\b"), "EkEkEiApp.cs names DisplayState.FullScreen");
    }
}
