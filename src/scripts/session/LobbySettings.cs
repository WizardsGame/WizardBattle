namespace WizardBattle.Session;

public sealed record LobbySettings(
    int PlayerSpeed = 5,
    int TimePerTurn = 15,
    int TimeToWrite = 15,
    int MaxRound = 100,
    int MaxPlayer = 2);
