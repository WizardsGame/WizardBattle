using System;
using System.Collections.Immutable;

namespace WizardBattle.Lessons;

// Неизменяемый снимок материала для запущенной игровой сессии на хосте.
public class SessionLesson
{
    public ImmutableDictionary<string, ImmutableArray<string>> SentencesByWord { get; }

    public ImmutableDictionary<string, string> SpellIdBySentence { get; }
    private readonly ImmutableDictionary<string, string> _referenceByChallengeId;
    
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

        _referenceByChallengeId = SpellIdBySentence.ToImmutableDictionary(
            entry => entry.Key,
            entry => entry.Key,
            StringComparer.Ordinal);
    }
    // Эталон с #...# для сверки ответа. null, если ChallengeId неизвестен.
    public string GetReference(string challengeId) =>
        !string.IsNullOrEmpty(challengeId) &&
        _referenceByChallengeId.TryGetValue(challengeId, out var reference)
            ? reference
            : null;

    // spellId, назначенный этому предложению. null, если ChallengeId неизвестен.
    public string GetSpellId(string challengeId) =>
        !string.IsNullOrEmpty(challengeId) &&
        SpellIdBySentence.TryGetValue(challengeId, out var spellId)
            ? spellId
            : null;

    // Маска для клиента: эталон с #...# → предложение с пропуском.
    // Замените "___" на нужный плейсхолдер, если требуется.
    public string GetMaskedSentence(string challengeId)
    {
        var reference = GetReference(challengeId);
        return reference == null ? null : MaskBlank(reference);
    }

    private static string MaskBlank(string template) =>
        System.Text.RegularExpressions.Regex.Replace(template, "#.+?#", "___");
}
