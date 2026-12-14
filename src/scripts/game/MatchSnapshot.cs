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
    PickupSnapshot[] Pickups);

public sealed record TurnSnapshot(int Round, int? ActivePlayerId, bool HasMoved, bool HasCast,
    double TurnSecondsLeft, double? WriteSecondsLeft);

public sealed record WizardSnapshot(int PlayerId, string Name, int X, int Y, int Health, int MaxHealth,
    bool IsConnected)
{
    [JsonIgnore] public Vector2I CurPosition => new(X, Y);
}

public sealed record PickupSnapshot(string Word, int X, int Y)
{
    [JsonIgnore] public Vector2I Cell => new(X, Y);
}
