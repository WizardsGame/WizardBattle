using System;
using System.Collections.Generic;
using System.Linq;
using WizardBattle.Lessons;

namespace WizardBattle.Game;

// Локальный обработчик хоста. Экран получает только представления выданных заданий.
internal sealed class CastResolver(SessionLesson lesson, SpellRegistry registry)
{
    private const int MaxOptions = 3;
    private readonly Dictionary<string, string> _offeredReferences = new(StringComparer.Ordinal);

    public IReadOnlyList<ChallengeView> Offer(string word)
    {
        ClearOffer();
        if (!lesson.SentencesByWord.TryGetValue(word, out var references))
            return [];

        var candidates = references.Where(reference => lesson.SpellIdBySentence.ContainsKey(reference) &&
            SentenceMarkup.TryValidate(reference, out _)).ToArray();
        Random.Shared.Shuffle(candidates.AsSpan());

        var options = new List<ChallengeView>(Math.Min(MaxOptions, candidates.Length));
        foreach (var reference in candidates.Take(MaxOptions))
        {
            var id = Guid.NewGuid().ToString("N");
            _offeredReferences.Add(id, reference);
            options.Add(new ChallengeView(id, word, SentenceMarkup.Mask(reference)));
        }

        return options;
    }

    public CastResult Submit(CastRequest request, CastContext context)
    {
        if (string.IsNullOrEmpty(request.ChallengeId) ||
            !_offeredReferences.TryGetValue(request.ChallengeId, out var reference))
            return CastResult.Rejected(null);

        ClearOffer();
        if (!lesson.SpellIdBySentence.TryGetValue(reference, out var spellId) ||
            registry.Get(spellId) is not { } spell)
            return CastResult.ConfigurationError();

        if (!spell.GetTargets(context).ContainsKey(request.TargetCell))
            return CastResult.Rejected(spellId);

        if (string.Equals(request.SubmittedSentence, reference, StringComparison.Ordinal))
            return spell.Cast(context) ? CastResult.Applied(spellId) : CastResult.Rejected(spellId);

        var punishment = registry.RandomPunishment();
        if (punishment == null) return CastResult.ConfigurationError();

        var selfTarget = context.WithTarget(context.Caster.CurPosition, context.Caster);
        return punishment.Cast(selfTarget)
            ? CastResult.Miscast(punishment.Id)
            : CastResult.ConfigurationError();
    }

    public void ClearOffer() => _offeredReferences.Clear();
}
