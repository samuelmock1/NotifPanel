namespace NotifPanel.Core;

/// <summary>An Apple device nearby, as it presents itself over Bluetooth LE.</summary>
/// <param name="Strength">Signal in dBm; nearer to 0 is closer.</param>
/// <param name="IsKnown">It has the name of an iPhone that is paired with this PC for sound.</param>
public sealed record NearbyPhone(ulong Address, int Strength, bool IsIPhone, bool IsKnown, bool IsPaired);

public static class PhoneChoice
{
    /// <summary>Weaker than this is not beside the PC, so probably somebody else's.</summary>
    public const int Near = -70;

    /// <summary>The iPhone to pair: the known one if it is there, otherwise the closest one.</summary>
    public static NearbyPhone? Best(IEnumerable<NearbyPhone> heard)
    {
        var phones = heard.Where(p => (p.IsIPhone || p.IsKnown) && p.Strength > Near).ToList();
        // The known one is paired already: then a stranger's must not be offered instead.
        if (phones.Any(p => p.IsKnown && p.IsPaired)) return phones.First(p => p.IsKnown && p.IsPaired);
        return phones.OrderByDescending(p => p.IsKnown).ThenBy(p => p.IsPaired).ThenByDescending(p => p.Strength).FirstOrDefault();
    }
}
