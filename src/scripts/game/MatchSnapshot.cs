using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Godot;
using WizardBattle.Session;

namespace WizardBattle.Game;

// Только публичные данные матча. Инвентари и эталоны заданий сюда не попадают.
public sealed record MatchSnapshot(
    string ArenaId,
    LobbySettings Settings,
    TurnSnapshot Turn,
    WizardSnapshot[] Wizards,
    PickupSnapshot[] Pickups,
    MatchResult Result)
{
    [JsonIgnore] public IEnumerable<WizardSnapshot> LivingWizards => Wizards.Where(w => w.IsAlive);
}

public enum MatchEndReason
{
    LastWizardStanding,
    AllEliminated,
    RoundLimit,
    AllDisconnected
}

public sealed record MatchResult(MatchEndReason Reason, int? WinnerId, PlayerStanding[] Standings);

public sealed record PlayerStanding(int PlayerId, int Place);

public sealed record TurnSnapshot(int Round, int? ActivePlayerId, bool HasMoved, bool HasCast,
    double TurnSecondsLeft, double? WriteSecondsLeft);

public sealed record WizardSnapshot(int PlayerId, string Name, int X, int Y, int Health, int MaxHealth,
    bool IsConnected, int? EliminationOrder, EliminationReason? EliminationReason)
{
    [JsonIgnore] public bool IsAlive => Health > 0 && IsConnected;
    [JsonIgnore] public Vector2I CurPosition => new(X, Y);
}

public sealed record PickupSnapshot(string Word, int X, int Y)
{
    [JsonIgnore] public Vector2I Cell => new(X, Y);
}
