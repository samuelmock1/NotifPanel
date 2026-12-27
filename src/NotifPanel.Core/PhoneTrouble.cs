namespace NotifPanel.Core;

/// <summary>Why no notifications come from the iPhone, as far as Windows can tell.</summary>
public enum PhoneTrouble { OutOfReach, NoBluetooth, BluetoothOff, NotPaired, SoundOnly, NotSharing }

public static class PhoneTroubles
{
    /// <param name="hasBluetooth">This PC has Bluetooth.</param>
    /// <param name="isOn">It is turned on.</param>
    /// <param name="pairedForData">A phone is paired over Bluetooth LE, which carries the notifications.</param>
    /// <param name="pairedForSound">A phone is paired over ordinary Bluetooth, for sound and calls.</param>
    /// <param name="answersWithoutSharing">The phone answers, but doesn't offer its notifications.</param>
    public static PhoneTrouble Find(bool hasBluetooth, bool isOn, bool pairedForData, bool pairedForSound, bool answersWithoutSharing) =>
        !hasBluetooth ? PhoneTrouble.NoBluetooth
        : !isOn ? PhoneTrouble.BluetoothOff
        : answersWithoutSharing ? PhoneTrouble.NotSharing
        : pairedForData ? PhoneTrouble.OutOfReach
        : pairedForSound ? PhoneTrouble.SoundOnly
        : PhoneTrouble.NotPaired;

    public static string Text(PhoneTrouble trouble) => trouble switch
    {
        PhoneTrouble.NoBluetooth => "This PC has no Bluetooth, or it isn't working. NotifPanel needs it to reach your iPhone.",
        PhoneTrouble.BluetoothOff => "Bluetooth is off on this PC. Turn it on to get your iPhone's notifications.",
        PhoneTrouble.NotPaired => "No iPhone is paired with this PC yet. Pair it in Windows' Bluetooth settings.",
        PhoneTrouble.SoundOnly => "Your iPhone is paired for sound only. Remove it from the Bluetooth lists on both the PC and the iPhone, then pair it again.",
        PhoneTrouble.NotSharing => "Your iPhone is connected, but it isn't sharing its notifications. On the iPhone, open Settings, Bluetooth, tap the i beside this PC and turn on Share System Notifications.",
        _ => "Can't reach your iPhone over Bluetooth. Keep it nearby with Bluetooth on. It connects by itself once it's found."
    };
}
