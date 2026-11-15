using System.Collections;
using System.Numerics;
using EkEkEi.Engine;
using EkEkEi.Tools;

namespace EkEkEi.Tests;

public class StepInputTests
{
    private static StepInput FromScript(string script) =>
        new([], InputScriptSettings.Parse(new Hashtable { [InputScriptSettings.Key] = script }).Events);

    [Fact]
    public void ScriptedW_IsHeldFromItsKeydownStep_UpToButNotIncludingItsKeyupStep()
    {
        // The P0b W route: keydown before main f0 (step 95), keyup before f60 (step 155).
        var input = FromScript("95:keydown=W,155:keyup=W");

        for (var step = 1; step <= 200; step++)
        {
            var state = input.Consume(step);
            var expected = step >= 95 && step <= 154;
            Assert.True(expected == state.IsHeld(HeldKeys.W), $"step {step}: W held {state.IsHeld(HeldKeys.W)}");
            Assert.Equal(expected ? HeldKeys.W : HeldKeys.None, state.Keys);
        }
    }

    [Fact]
    public void ScriptedW_HeldExactly60Steps_EdgesChecked()
    {
        var input = FromScript("95:keydown=W,155:keyup=W");
        var held = new List<int>();
        for (var step = 1; step <= 300; step++)
        {
            if (input.Consume(step).IsHeld(HeldKeys.W))
            {
                held.Add(step);
            }
        }

        Assert.Equal(60, held.Count);
        Assert.Equal(95, held[0]);
        Assert.Equal(154, held[^1]);
    }

    [Theory]
    [InlineData("A", HeldKeys.A)]
    [InlineData("S", HeldKeys.S)]
    [InlineData("D", HeldKeys.D)]
    [InlineData("d", HeldKeys.D)]
    public void ScriptedAsd_ParseAndHold(string letter, HeldKeys key)
    {
        var input = FromScript($"10:keydown={letter},12:keyup={letter}");

        Assert.False(input.Consume(9).IsHeld(key));
        Assert.True(input.Consume(10).IsHeld(key));
        Assert.True(input.Consume(11).IsHeld(key));
        Assert.False(input.Consume(12).IsHeld(key));
    }

    [Fact]
    public void TwoScriptedKeys_OverlapAsTheCornerRoute()
    {
        // corner: W and A down before f0, both up before f200.
        var input = FromScript("95:keydown=W,95:keydown=A,295:keyup=W,295:keyup=A");

        Assert.Equal(HeldKeys.None, input.Consume(94).Keys);
        Assert.Equal(HeldKeys.W | HeldKeys.A, input.Consume(95).Keys);
        Assert.True(input.Consume(294).IsHeld(HeldKeys.W | HeldKeys.A));
        Assert.Equal(HeldKeys.None, input.Consume(295).Keys);
    }

    [Fact]
    public void RealFrameKeys_OrWithScriptedKeys_AndAreOverwrittenEachFrame()
    {
        var input = FromScript("1:keydown=W");

        input.Frame(new FrameInput(false, false, false, false, false, false, Vector2.Zero, Keys: HeldKeys.D));
        Assert.Equal(HeldKeys.W | HeldKeys.D, input.Consume(1).Keys);

        // A held real key persists across steps until the next frame overwrites it.
        Assert.Equal(HeldKeys.W | HeldKeys.D, input.Consume(2).Keys);

        input.Frame(new FrameInput(false, false, false, false, false, false, Vector2.Zero, Keys: HeldKeys.None));
        Assert.Equal(HeldKeys.W, input.Consume(3).Keys);
    }

    [Fact]
    public void RealFrameKeys_WithoutScript_AreReported()
    {
        var input = new StepInput();
        input.Frame(new FrameInput(false, false, false, false, false, false, Vector2.Zero, Keys: HeldKeys.S | HeldKeys.A));

        var state = input.Consume(1);

        Assert.True(state.IsHeld(HeldKeys.S));
        Assert.True(state.IsHeld(HeldKeys.A));
        Assert.False(state.IsHeld(HeldKeys.W));
        Assert.False(state.IsHeld(HeldKeys.None));
    }

    [Fact]
    public void LeftRelease_IsLatchedForOneStep()
    {
        var input = new StepInput();
        input.Frame(new FrameInput(false, true, false, false, false, false, Vector2.Zero));

        Assert.True(input.Consume(1).LeftReleased);
        Assert.False(input.Consume(2).LeftReleased);
    }

    [Fact]
    public void Autoclick_ReleasesAtThePictureCentre()
    {
        var input = new StepInput([5]);

        var state = input.Consume(5);

        Assert.True(state.LeftReleased);
        Assert.Equal(new Vector2(400f, 400f), state.MousePosition);
        Assert.Equal(new Vector2(400f, 400f), StepInput.AutoclickPosition);
    }
}
