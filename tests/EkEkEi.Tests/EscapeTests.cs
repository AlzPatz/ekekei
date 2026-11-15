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
}

/// <summary>An <see cref="IInput"/> fake: Esc pressed/released as given, every other member its type's default.</summary>
public class FakeInput : DispatchProxy
{
    public bool EscPressed { get; set; }

    public bool EscReleased { get; set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var isEsc = args is { Length: > 0 } && args[0] is KeyCode k && k == KeyCode.Escape;
        return targetMethod!.Name switch
        {
            "WasKeyReleasedThisFrame" when isEsc => EscReleased,
            "WasKeyPressedThisFrame" when isEsc => EscPressed,
            _ => PlainProxy.Default(targetMethod),
        };
    }
}

/// <summary>An <see cref="IServices"/> fake whose <see cref="IServices.Input"/> is a <see cref="FakeInput"/>.</summary>
public class FakeInputServices : DispatchProxy
{
    public IInput InputProxy { get; set; } = null!;

    public static IServices Create(bool escReleased, bool escPressed = false)
    {
        var input = DispatchProxy.Create<IInput, FakeInput>();
        var fake = (FakeInput)(object)input;
        fake.EscPressed = escPressed;
        fake.EscReleased = escReleased;
        var services = DispatchProxy.Create<IServices, FakeInputServices>();
        ((FakeInputServices)(object)services).InputProxy = input;
        return services;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == "get_Input" ? InputProxy : PlainProxy.Default(targetMethod);
}
