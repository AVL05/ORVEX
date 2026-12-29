using System.Diagnostics;
using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

public class ProcessProbeTests
{
    [Fact]
    public void ARunningProcessAnswersWithWhatDotNetReports()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var self = Process.GetCurrentProcess();
        Assert.True(ProcessProbe.Running(self.Id));
        var times = ProcessProbe.Times(self.Id);
        Assert.NotNull(times);
        Assert.Equal(self.StartTime.ToFileTimeUtc(), times.Value.Started);
        Assert.True(times.Value.Cpu > TimeSpan.Zero);
    }

    [Fact]
    public void AnExitedProcessIsNotRunning()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
        var pid = child.Id;
        child.WaitForExit();
        Assert.False(ProcessProbe.Running(pid)); // the handle above is still open, so the PID cannot have been reused
    }

    [Fact]
    public void APidThatNamesNoProcessIsNeitherRunningNorReadable()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.False(ProcessProbe.Running(int.MaxValue - 3));
        Assert.Null(ProcessProbe.Times(int.MaxValue - 3));
    }
}
