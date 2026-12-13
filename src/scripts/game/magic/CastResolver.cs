using System;
using System.Collections.Generic;
using System.Linq;
using WizardBattle.Lessons;

namespace WizardBattle.Game;

// Один экземпляр на игрока. Эталоны остаются у хоста до расходования слова.
internal sealed class CastResolver(SessionLesson lesson, SpellRegistry registry)
{
    private const int MaxOptions = 3;
    private sealed record Entry(InventoryWordData Data, Dictionary<string, string> References);
    private readonly SortedDictionary<string, Entry> _inventory = new(StringComparer.Ordinal);

    public IEnumerable<InventoryWordData> Inventory => _inventory.Values.Select(entry => entry.Data);

    public bool TryCollect(string word)
    {
        if (_inventory.ContainsKey(word) || !lesson.SentencesByWord.TryGetValue(word, out var references))
            return false;

        var candidates = references.Where(reference =>
            lesson.SpellIdBySentence.TryGetValue(reference, out var spellId) &&
            registry.Get(spellId) != null && SentenceMarkup.TryValidate(reference, out _)).ToArray();
        if (candidates.Length == 0) return false;

        Random.Shared.Shuffle(candidates.AsSpan());
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        var options = new List<SpellOption>();
        foreach (var reference in candidates.Take(MaxOptions))
        {
            var id = Guid.NewGuid().ToString("N");
            answers.Add(id, reference);
            options.Add(new SpellOption(id, lesson.SpellIdBySentence[reference], SentenceMarkup.Mask(reference)));
        }

        _inventory.Add(word, new Entry(new InventoryWordData(word, options.AsReadOnly()), answers));
        return true;
    }

    public CastResult Submit(string word, CastRequest request, CastContext context)
    {
        if (string.IsNullOrEmpty(request.ChallengeId) || !_inventory.TryGetValue(word, out var entry) ||
            !entry.References.TryGetValue(request.ChallengeId, out var reference))
            return CastResult.Rejected(null);

        var result = Resolve(request, context, reference);
        if (result.Outcome is CastOutcome.Applied or CastOutcome.Miscast)
            _inventory.Remove(word);
        return result;
    }

    private CastResult Resolve(CastRequest request, CastContext context, string reference)
    {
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
}
