using System.Reflection;
using Yak2D;
using EkEkEi.Engine;

namespace EkEkEi.Tests;

/// <summary>Esc quits: <see cref="EscapeGuard.RequestsQuit"/> and <see cref="EkEkEiApp.Update"/> returning false.</summary>
public class EscapeTests
{
    [Fact]
    public void EscRelease_RequestsQuit()
    {
        var guard = new EscapeGuard();

        Assert.True(guard.RequestsQuit(escPressed: false, escReleased: true));
    }

    [Fact]
    public void EscPressAlone_DoesNotRequestQuit()
    {
        var guard = new EscapeGuard();

        Assert.False(guard.RequestsQuit(escPressed: true, escReleased: false));
        Assert.False(guard.RequestsQuit(escPressed: false, escReleased: false));
        // The release a frame later quits.
        Assert.True(guard.RequestsQuit(escPressed: false, escReleased: true));
    }

    [Fact]
    public void Guard_IsResetAfterARelease()
    {
        var guard = new EscapeGuard();

        // An Esc pressed during a text entry swallows its release ...
        Assert.False(guard.FilterRelease(escPressed: true, escReleased: false, textEntryActive: true));
        Assert.False(guard.RequestsQuit(escPressed: false, escReleased: true));
        // ... and that release disarms the guard, so the next Esc release quits.
        Assert.True(guard.RequestsQuit(escPressed: false, escReleased: true));
    }

    [Fact]
    public void AppUpdate_ReturnsFalse_WhenEscIsReleased_AndTrueOtherwise()
    {
        var app = new EkEkEiApp();
        app.OnStartup();

        Assert.True(app.Update(FakeInputServices.Create(escReleased: false), 1f / 60f));
        Assert.True(app.Update(FakeInputServices.Create(escReleased: false, escPressed: true), 1f / 60f));
        Assert.False(app.Update(FakeInputServices.Create(escReleased: true), 1f / 60f));
    }

    /// <summary>Esc quits in every screen: a fresh app driven to clicktoplay, splash and main in turn.</summary>
    [Theory]
    [InlineData(0, "clicktoplay")]
    [InlineData(1, "splash")]
    [InlineData(2, "main")]
    public void AppUpdate_ReturnsFalse_OnEscRelease_InEveryScreen(int cycles, string screen)
    {
        var app = new EkEkEiApp();
        app.OnStartup();
        app.Scenes.Start();
        for (var i = 0; i < cycles; i++)
        {
            app.Scenes.Cycle();
        }

        Assert.Equal(screen, app.Scenes.Current.Name);
        Assert.False(app.Update(FakeInputServices.Create(escReleased: true), 1f / 60f));
        // The Esc frame's one step does not leave the screen (splash lasts 61 steps).
        Assert.Equal(screen, app.Scenes.Current.Name);
    }
}

/// <summary>
/// An <see cref="IInput"/> fake: Esc pressed/released, F2 released and F11 released as given, every other member its
/// type's default.
/// </summary>
public class FakeInput : DispatchProxy
{
    public bool EscPressed { get; set; }

    public bool EscReleased { get; set; }

    public bool F2Released { get; set; }

    public bool F11Released { get; set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var key = args is { Length: > 0 } && args[0] is KeyCode k ? k : (KeyCode?)null;
        return targetMethod!.Name switch
        {
            "WasKeyReleasedThisFrame" when key == KeyCode.Escape => EscReleased,
            "WasKeyReleasedThisFrame" when key == KeyCode.F2 => F2Released,
            "WasKeyReleasedThisFrame" when key == KeyCode.F11 => F11Released,
            "WasKeyPressedThisFrame" when key == KeyCode.Escape => EscPressed,
            _ => PlainProxy.Default(targetMethod),
        };
    }
}

/// <summary>
/// An <see cref="IDisplay"/> fake: <see cref="IDisplay.DisplayState"/> reports <see cref="State"/>, and every
/// <see cref="IDisplay.SetDisplayState"/> is recorded in <see cref="SetStates"/>; every other member its type's default.
/// </summary>
public class RecordingDisplay : DispatchProxy
{
    public DisplayState State { get; set; }

    public List<DisplayState> SetStates { get; } = new();

    public static IDisplay Create(DisplayState state)
    {
        var display = DispatchProxy.Create<IDisplay, RecordingDisplay>();
        ((RecordingDisplay)(object)display).State = state;
        return display;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod!.Name)
        {
            case "get_DisplayState":
                return State;
            case "SetDisplayState":
                SetStates.Add((DisplayState)args![0]!);
                return PlainProxy.Default(targetMethod);
            default:
                return PlainProxy.Default(targetMethod);
        }
    }
}

/// <summary>
/// An <see cref="IServices"/> fake whose <see cref="IServices.Input"/> is a <see cref="FakeInput"/> and whose
/// <see cref="IServices.Display"/> is the given display (null when none is given).
/// </summary>
public class FakeInputServices : DispatchProxy
{
    public IInput InputProxy { get; set; } = null!;

    public IDisplay? DisplayProxy { get; set; }

    public static IServices Create(
        bool escReleased, bool escPressed = false, bool f2Released = false, bool f11Released = false,
        IDisplay? display = null)
    {
        var input = DispatchProxy.Create<IInput, FakeInput>();
        var fake = (FakeInput)(object)input;
        fake.EscPressed = escPressed;
        fake.EscReleased = escReleased;
        fake.F2Released = f2Released;
        fake.F11Released = f11Released;
        var services = DispatchProxy.Create<IServices, FakeInputServices>();
        var fakeServices = (FakeInputServices)(object)services;
        fakeServices.InputProxy = input;
        fakeServices.DisplayProxy = display;
        return services;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name switch
        {
            "get_Input" => InputProxy,
            "get_Display" => DisplayProxy,
            _ => PlainProxy.Default(targetMethod),
        };
}
