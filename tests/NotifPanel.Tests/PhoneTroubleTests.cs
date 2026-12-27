using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PhoneTroubleTests
{
    [Theory]
    [InlineData(false, false, false, false, false, PhoneTrouble.NoBluetooth)]
    [InlineData(true, false, true, true, true, PhoneTrouble.BluetoothOff)]
    [InlineData(true, true, false, false, false, PhoneTrouble.NotPaired)]
    [InlineData(true, true, false, true, false, PhoneTrouble.SoundOnly)]
    [InlineData(true, true, true, true, true, PhoneTrouble.NotSharing)]
    [InlineData(true, true, true, true, false, PhoneTrouble.OutOfReach)]
    [InlineData(true, true, true, false, false, PhoneTrouble.OutOfReach)]
    public void Says_what_is_really_wrong(bool has, bool on, bool data, bool sound, bool silent, PhoneTrouble expected) =>
        Assert.Equal(expected, PhoneTroubles.Find(has, on, data, sound, silent));

    [Fact]
    public void Every_trouble_has_its_own_text() =>
        Assert.Equal(Enum.GetValues<PhoneTrouble>().Length, Enum.GetValues<PhoneTrouble>().Select(PhoneTroubles.Text).Distinct().Count());
}
