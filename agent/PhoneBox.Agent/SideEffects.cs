namespace PhoneBox.Agent;

/// <summary>
/// The test suite's safety switch. The tests run the real Windows build, so whatever would act on the computer itself
/// (keys and the mouse, locking or sleeping it, power plans, windows, the volume and audio devices, media playback, the
/// clipboard, the browser, adb from the PATH) does nothing while <see cref="Blocked"/> is on, and reports success where
/// its caller expects an answer. The test project turns it on before any test runs; the agent never does.
/// </summary>
internal static class SideEffects
{
    internal static volatile bool Blocked;
}
