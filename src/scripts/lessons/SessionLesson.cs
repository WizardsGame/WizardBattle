using System;
using System.Collections.Immutable;

namespace WizardBattle.Lessons;

// Неизменяемый снимок материала для запущенной игровой сессии на хосте.
public class SessionLesson
{
    public ImmutableDictionary<string, ImmutableArray<string>> SentencesByWord { get; }

    public ImmutableDictionary<string, string> SpellIdBySentence { get; }
    // spellId → (word, reference)
    private readonly ImmutableDictionary<string, (string Word, string Reference)> _challengeBySpellId;

    public SessionLesson(LessonDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(draft.SentencesByWord);
        ArgumentNullException.ThrowIfNull(draft.SpellIdBySentence);

        // Копируем и словарь, и вложенные списки: последующее редактирование
        // черновика не должно менять материал уже запущенной сессии.
        SentencesByWord = draft.SentencesByWord.ToImmutableDictionary(
            entry => entry.Key,
            entry => entry.Value.ToImmutableArray(),
            StringComparer.Ordinal);

        SpellIdBySentence = draft.SpellIdBySentence.ToImmutableDictionary(
            StringComparer.Ordinal);

        var bySpell = new System.Collections.Generic.Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var (word, sentences) in SentencesByWord)
            foreach (var sentence in sentences)
                if (SpellIdBySentence.TryGetValue(sentence, out var spellId) && !bySpell.ContainsKey(spellId))
                    bySpell[spellId] = (word, sentence);

        _challengeBySpellId = bySpell.ToImmutableDictionary(StringComparer.Ordinal);
    }

    public (string Word, string Reference)? GetChallengeBySpellId(string spellId) =>
        _challengeBySpellId.TryGetValue(spellId, out var v) ? v : null;

    // Эталон с #...# для сверки ответа. null, если ChallengeId неизвестен.
    public string GetReference(string challengeId) =>
        SpellIdBySentence.ContainsKey(challengeId) ? challengeId : null;

    // spellId, назначенный этому предложению. null, если ChallengeId неизвестен.
    public string GetSpellId(string challengeId) =>
        SpellIdBySentence.TryGetValue(challengeId, out var id) ? id : null;

    // Маска для клиента: #...# → фиксированное "_____".
    public string GetMaskedSentence(string reference) =>
        MaskBlank(reference);

    private const int BlankLength = 5;
    private static string MaskBlank(string template) =>
        System.Text.RegularExpressions.Regex.Replace(
            template, "#.+?#", new string('_', BlankLength));

    // Только на хосте: правильная форма из #...#.
    public static string ExtractBlank(string reference)
    {
        var m = System.Text.RegularExpressions.Regex.Match(reference, "#(.+?)#");
        return m.Success ? m.Groups[1].Value : null;
    }
}