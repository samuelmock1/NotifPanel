using System.Globalization;

namespace NotifPanel.Core;

/// <summary>One reading of how busy the PC is. Null means Windows doesn't say.</summary>
public sealed record PcReading(double? Cpu, double? CpuMhz, double? Gpu, double? GpuDegrees, double RamUsed, double RamTotal, double DiskFree, double DiskTotal);

/// <param name="Percent">0 to 100.</param>
public sealed record HealthPart(string Name, int Percent, string Detail, string Tip, bool IsHigh);

/// <summary>Turns a reading into what the panel shows. Sizes are in bytes.</summary>
public static class PcHealth
{
    private const double Giga = 1024.0 * 1024 * 1024;

    /// <summary>
    /// Windows gives one number per program for each part of the graphics card, such as "pid_12_luid_0x0_0x1_phys_0_eng_0_engtype_3D".
    /// Like Task Manager, add up the programs, then take the busiest part.
    /// </summary>
    public static double? GpuUse(IEnumerable<(string Name, double Percent)> engines)
    {
        var parts = engines.GroupBy(e => e.Name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase) is >= 0 and var at ? e.Name[at..] : e.Name)
            .Select(g => g.Sum(e => e.Percent)).ToList();
        return parts.Count == 0 ? null : Math.Clamp(parts.Max(), 0, 100);
    }

    public static List<HealthPart> Describe(PcReading r)
    {
        var parts = new List<HealthPart>();
        static string Text(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
        static int Whole(double percent) => (int)Math.Round(Math.Clamp(percent, 0, 100));
        if (r.Cpu is { } cpu)
            parts.Add(new("CPU", Whole(cpu), r.CpuMhz is > 0 and var mhz ? Text($"{mhz / 1000:0.0} GHz") : "", "How busy the processor is", cpu >= 90));
        if (r.Gpu is { } gpu)
            parts.Add(new("GPU", Whole(gpu), r.GpuDegrees is { } hot ? Text($"{hot:0} °C") : "", "How busy the graphics card is, and its temperature", gpu >= 97 || r.GpuDegrees >= 85));
        if (r.RamTotal > 0)
            parts.Add(new("RAM", Whole(100 * r.RamUsed / r.RamTotal), Text($"{r.RamUsed / Giga:0.0} GB"), Text($"Memory: {r.RamUsed / Giga:0.0} of {r.RamTotal / Giga:0.0} GB in use"), r.RamUsed / r.RamTotal >= 0.9));
        if (r.DiskTotal > 0)
            parts.Add(new("Disk", Whole(100 - 100 * r.DiskFree / r.DiskTotal), Text($"{r.DiskFree / Giga:0} GB free"), Text($"Windows' drive: {r.DiskFree / Giga:0} of {r.DiskTotal / Giga:0} GB free"), r.DiskFree / r.DiskTotal <= 0.1));
        return parts;
    }
}
