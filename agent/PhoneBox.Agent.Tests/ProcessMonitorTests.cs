using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class ProcessMonitorTests
{
    private static ProcessMonitor NewMonitor() =>
        new(NullLogger<ProcessMonitor>.Instance, new SessionMonitor(NullLogger<SessionMonitor>.Instance));

    private static void SampleTwice(ProcessMonitor mon)
    {
        mon.Sample();
        mon.Sample();
    }

    [Fact]
    public void NonMacOsDoesNotListPid0InSnapshot()
    {
        if (OperatingSystem.IsMacOS()) return;

        var mon = NewMonitor();
        SampleTwice(mon);
        Assert.DoesNotContain(mon.Snapshot(), g => g.Name.Equals("Idle", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(mon.Snapshot(), g => g.Name.Equals("kernel_task", StringComparison.OrdinalIgnoreCase));
    }
}
