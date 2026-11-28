using System.Runtime.CompilerServices;

namespace PhoneBox.Agent.Tests;

/// <summary>
/// The tests run the real Windows build of the agent: before any test runs, everything that would act on this computer
/// (keys, the mouse, locking or sleeping it, the volume, media, the clipboard, the browser, a real adb) is switched off.
/// </summary>
internal static class TestSafety
{
    [ModuleInitializer]
    internal static void BlockSideEffects() => SideEffects.Blocked = true;
}

/// <summary>Tests that start real processes against a deadline run apart from the other collections (upstream 0.9.32).</summary>
[Xunit.CollectionDefinition("Process deadline", DisableParallelization = true)]
public sealed class ProcessDeadlineCollection { }
