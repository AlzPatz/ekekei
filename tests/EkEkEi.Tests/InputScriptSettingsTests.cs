using System.Collections;
using System.Numerics;
using EkEkEi.Engine;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

public class InputScriptSettingsTests
{
    private static IReadOnlyList<InputScriptEvent> Parse(string? raw) =>
        InputScriptSettings.Parse(new Hashtable { [InputScriptSettings.Key] = raw }).Events;

    [Fact]
    public void Key_IsEkekeiInputScript()
    {
        Assert.Equal("EKEKEI_INPUT_SCRIPT", InputScriptSettings.Key);
    }

    [Fact]
    public void KeydownAndKeyup_Parse()
    {
        var events = Parse("95:keydown=W,155:keyup=W");

        Assert.Equal(
            new[]
            {
                new InputScriptEvent(95, InputScriptKind.KeyDown, Vector2.Zero, HeldKeys.W),
                new InputScriptEvent(155, InputScriptKind.KeyUp, Vector2.Zero, HeldKeys.W),
            },
            events);
    }

    [Fact]
    public void KeyLetters_AreCaseInsensitive_AndCoverWasd()
    {
        var events = Parse("1:keydown=w,2:keydown=a,3:keydown=S,4:keyup=d");

        Assert.Equal(new[] { HeldKeys.W, HeldKeys.A, HeldKeys.S, HeldKeys.D }, events.Select(e => e.Key).ToArray());
        Assert.Equal(InputScriptKind.KeyUp, events[3].Kind);
    }

    [Theory]
    [InlineData("10:keydown=Q")]
    [InlineData("10:keydown=")]
    [InlineData("10:keydown=WA")]
    [InlineData("10:keyup=Space")]
    [InlineData("x:keydown=W")]
    [InlineData("-1:keydown=W")]
    [InlineData("10:hold=W")]
    [InlineData("10:move=1")]
    [InlineData("")]
    public void BadEntry_IsIgnored(string bad)
    {
        var events = Parse($"5:press,{bad},20:release");

        Assert.Equal(new[] { 5, 20 }, events.Select(e => e.Tick).ToArray());
    }

    [Fact]
    public void PressReleaseAndMove_StillParse()
    {
        var events = Parse("33:release,1:press,2:move=780/270");

        Assert.Equal(new[] { 1, 2, 33 }, events.Select(e => e.Tick).ToArray());
        Assert.Equal(InputScriptKind.Press, events[0].Kind);
        Assert.Equal(new Vector2(780f, 270f), events[1].Position);
        Assert.Equal(InputScriptKind.Release, events[2].Kind);
    }

    [Fact]
    public void SameTickEvents_KeepTheirListedOrder()
    {
        var events = Parse("420:keyup=D,420:keyup=W,330:keydown=W,0:keydown=D");

        Assert.Equal(
            new[] { (0, HeldKeys.D), (330, HeldKeys.W), (420, HeldKeys.D), (420, HeldKeys.W) },
            events.Select(e => (e.Tick, e.Key)).ToArray());
    }

    [Fact]
    public void Unset_IsNoScript()
    {
        Assert.Empty(InputScriptSettings.Parse(new Hashtable()).Events);
        Assert.Empty(Parse("   "));
    }
}
