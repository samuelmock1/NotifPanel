namespace NotifPanel.Core;

/// <summary>
/// Decides whether the PC and the iPhone are showing one song twice. Spotify does this: the phone shows what the PC plays.
/// </summary>
public sealed class SameSong(TimeProvider? clock = null)
{
    /// <summary>After a skip, one of the two changes a little later than the other.</summary>
    private static readonly TimeSpan CatchUp = TimeSpan.FromSeconds(8);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset _until;

    public static bool Matches(string titleA, string artistA, string titleB, string artistB)
    {
        (titleA, artistA, titleB, artistB) = (titleA.Trim(), artistA.Trim(), titleB.Trim(), artistB.Trim());
        // One side often names only the first artist. An empty artist matches any.
        return titleA.Length > 0 && titleA.Equals(titleB, StringComparison.OrdinalIgnoreCase)
            && (artistA.Contains(artistB, StringComparison.OrdinalIgnoreCase) || artistB.Contains(artistA, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Which of the two to show. Call each time either is read.</summary>
    public (bool Pc, bool Phone) Choose(bool matches, bool pcPlaying, bool phonePlaying)
    {
        var now = _clock.GetUtcNow();
        if (matches) _until = now + CatchUp;
        else if (now >= _until || !pcPlaying) return (true, true);
        return phonePlaying && !pcPlaying ? (false, true) : (true, false);
    }
}
