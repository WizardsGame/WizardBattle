using Godot;
using WizardBattle.Session;

public partial class LobbyJoin : CanvasLayer
{
    [Export] public string BackScenePath = "res://src/scenes/main/main.tscn";
    [Export] public string JoinLobbyScenePath = "res://src/scenes/lobby/lobby_waiting.tscn";

    public override void _Ready()
    {
        var joinLobbyButton = GetNode<Button>("%JoinLobbyButton");
        var backButton = GetNode<Button>("%BackButton");

        joinLobbyButton.Pressed += OnJoinLobbyButtonPressed;
        backButton.Pressed += OnBackButtonPressed;
    }

    private void OnJoinLobbyButtonPressed()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        var error = GetTree().ChangeSceneToFile(JoinLobbyScenePath);
        if (error == Error.Ok)
        {
            // Пока транспорта нет, открываем локальное представление игрока.
            session.BeginPlayerWaiting();
        }
        else
        {
            GD.PushError($"Не удалось открыть сцену {JoinLobbyScenePath}: {error}");
        }
    }

    private void OnBackButtonPressed()
    {
        GD.Print("Нажата кнопка: Крестик");

        if (ResourceLoader.Exists(BackScenePath))
        {
            GetTree().ChangeSceneToFile(BackScenePath);
        }
        else
        {
            GD.PrintErr($"Ошибка: Сцена по пути {BackScenePath} не найдена!");
        }
    }
}
