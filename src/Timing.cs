using System.Diagnostics;

namespace LiveWallpaper;

/// <summary>For measuring start-up: with LIVEWALL_TIMING set, writes how long after the process started each step
/// was reached to Data\timing.txt. Does nothing otherwise.</summary>
static class Timing
{
    static readonly bool on = Environment.GetEnvironmentVariable("LIVEWALL_TIMING") is { Length: > 0 };
    static readonly DateTime start = Process.GetCurrentProcess().StartTime;

    public static void Mark(string step)
    {
        if (!on) return;
        try
        {
            Directory.CreateDirectory(Library.DataDir);
            File.AppendAllText(Path.Combine(Library.DataDir, "timing.txt"),
                $"{(DateTime.Now - start).TotalMilliseconds,6:0} ms  {step}\n");
        }
        catch (IOException) { }
    }
}
