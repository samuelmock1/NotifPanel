using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PcHealthTests
{
    private const double Giga = 1024.0 * 1024 * 1024;

    [Fact]
    public void Graphics_use_is_the_busiest_part_added_up_over_programs()
    {
        Assert.Equal(35, PcHealth.GpuUse([("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20), ("pid_22_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 15), ("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_Copy", 30)]));
        Assert.Equal(100, PcHealth.GpuUse([("pid_1_luid_a", 80), ("pid_2_luid_a", 80)]));
        Assert.Null(PcHealth.GpuUse([]));
    }

    [Fact]
    public void Leaves_out_what_Windows_does_not_say_and_marks_what_is_nearly_full()
    {
        var parts = PcHealth.Describe(new(104, null, null, null, 15 * Giga, 16 * Giga, 200 * Giga, 1000 * Giga));
        Assert.Equal(["CPU", "RAM", "Disk"], parts.Select(p => p.Name));
        Assert.Equal([100, 94, 80], parts.Select(p => p.Percent));
        Assert.Equal([true, true, false], parts.Select(p => p.IsHigh));
        Assert.True(PcHealth.Describe(new(1, 4000, 10, 90, 1, 16, 1, 1)).Single(p => p.Name == "GPU").IsHigh);
    }
}
