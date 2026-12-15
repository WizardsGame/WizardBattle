using System.Collections.Generic;
using Godot;

namespace WizardBattle.Game;

public enum CastOutcome
{
    Applied,             // ответ верный, эффект применён
    Miscast,             // ответ неверный, применено наказание
    Rejected,            // ответ верный, но цель/действие недопустимы
    ConfigurationError,  // задание или заклинание не найдено — без наказания
    TargetLost           // цель выбыла во время ввода, попытка сохранена
}

public sealed record InventoryWordData(string Word, IReadOnlyList<SpellOption> Options);

public sealed record SpellOption(string ChallengeId, string SpellId, string MaskedSentence);

public readonly record struct CastRequest(string ChallengeId, string SubmittedSentence, Vector2I TargetCell);

public readonly record struct CastResult(CastOutcome Outcome, string SpellId)
{
    public static CastResult Applied(string spellId) => new(CastOutcome.Applied, spellId);
    public static CastResult Miscast(string punishmentId) => new(CastOutcome.Miscast, punishmentId);
    public static CastResult Rejected(string spellId) => new(CastOutcome.Rejected, spellId);
    public static CastResult ConfigurationError() => new(CastOutcome.ConfigurationError, null);
}
