using NotifPanel.Core;

namespace NotifPanel.Tests;

public class PhoneChoiceTests
{
    private static NearbyPhone P(ulong id, int strength, bool iphone = true, bool known = false, bool paired = false) => new(id, strength, iphone, known, paired);

    [Fact] public void Nothing_near_gives_nothing() => Assert.Null(PhoneChoice.Best([P(1, -85), P(2, -30, iphone: false)]));
    [Fact] public void The_known_one_wins_from_a_closer_one() => Assert.Equal(2ul, PhoneChoice.Best([P(1, -30), P(2, -60, known: true)])!.Address);
    [Fact] public void Otherwise_the_closest() => Assert.Equal(2ul, PhoneChoice.Best([P(1, -60), P(2, -35), P(3, -50)])!.Address);
    [Fact] public void A_paired_one_comes_after_an_unpaired_one() => Assert.Equal(1ul, PhoneChoice.Best([P(1, -60), P(2, -35, paired: true)])!.Address);
    [Fact] public void Never_a_stranger_when_the_known_one_is_paired() => Assert.Equal(2ul, PhoneChoice.Best([P(1, -30), P(2, -60, known: true, paired: true)])!.Address);
}
