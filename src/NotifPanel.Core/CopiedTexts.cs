namespace NotifPanel.Core;

/// <summary>The last few texts that were copied, newest first. Only ever in memory.</summary>
public sealed class CopiedTexts
{
    public const int Most = 5, MostLetters = 20_000;
    private readonly List<string> _texts = [];
    public IReadOnlyList<string> Texts => _texts;

    /// <returns>Whether the list changed.</returns>
    public bool Add(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MostLetters || (_texts.Count > 0 && _texts[0] == text)) return false;
        _texts.Remove(text);
        _texts.Insert(0, text);
        if (_texts.Count > Most) _texts.RemoveAt(Most);
        return true;
    }

    public void Clear() => _texts.Clear();
}
