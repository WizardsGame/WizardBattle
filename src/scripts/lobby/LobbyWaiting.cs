using Godot;
using WizardBattle.Session;

public partial class LobbyWaiting : CanvasLayer
{
    [Export] public string MainMenuScenePath = "res://src/scenes/main/main.tscn";
    [Export] public string MatchScenePath = "res://src/scenes/game/match.tscn";

    private GameSession _session;
    private ItemList _players;
    private SpinBox _playerSpeed;
    private SpinBox _timePerTurn;
    private SpinBox _timeToWrite;
    private SpinBox _maxRound;
    private SpinBox _maxPlayer;
    private Button _startButton;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _players = GetNode<ItemList>("%Players");
        _startButton = GetNode<Button>("%StartButton");
        GetNode<Label>("%LobbyTitle").Text = _session.LobbyTitle;
        GetNode<PanelContainer>("%SettingsPanel").Visible = _session.IsHost;
        GetNode<Label>("%WaitingLabel").Visible = !_session.IsHost;
        GetNode<Button>("%MainMenuButton").Pressed += ReturnToMainMenu;
        _startButton.Visible = _session.IsHost;
        _startButton.Disabled = _session.Draft is null;
        _startButton.Pressed += StartMatch;

        if (_session.IsHost)
        {
            var settings = _session.Settings;
            _playerSpeed = BindSetting("%PlayerSpeed", settings.PlayerSpeed);
            _timePerTurn = BindSetting("%TimePerTurn", settings.TimePerTurn);
            _timeToWrite = BindSetting("%TimeToWrite", settings.TimeToWrite);
            _maxRound = BindSetting("%MaxRound", settings.MaxRound);
            _maxPlayer = BindSetting("%MaxPlayer", settings.MaxPlayer);
        }

        _session.PlayersChanged += RenderPlayers;
        RenderPlayers();
    }

    public override void _ExitTree()
    {
        if (_session != null) _session.PlayersChanged -= RenderPlayers;
    }

    private SpinBox BindSetting(string path, int value)
    {
        var field = GetNode<SpinBox>(path);
        field.SetValueNoSignal(value);
        field.ValueChanged += _ => UpdateSettings();
        return field;
    }

    private void RenderPlayers()
    {
        _players.Clear();
        foreach (var name in _session.Players.Values)
            _players.AddItem(name);

        // TODO: удалить тестовых игроков после подключения сетевого списка игроков.
        if (_players.ItemCount == 0)
        {
            _players.AddItem("Игрок 1");
            _players.AddItem("Игрок 2");
        }

        if (_maxPlayer != null)
            _maxPlayer.MinValue = System.Math.Max(1, _session.Players.Count);
    }

    private bool UpdateSettings()
    {
        return _session.TrySetLobbySettings(new LobbySettings(
            (int)_playerSpeed.Value, (int)_timePerTurn.Value, (int)_timeToWrite.Value,
            (int)_maxRound.Value, (int)_maxPlayer.Value));
    }

    private void StartMatch()
    {
        if (!_session.IsHost || _session.Draft is null || !UpdateSettings()) return;

        if (ChangeScene(MatchScenePath))
            _session.StartMatch();
    }

    private void ReturnToMainMenu()
    {
        if (ChangeScene(MainMenuScenePath))
            _session.EndSession();
    }

    private bool ChangeScene(string path)
    {
        var error = GetTree().ChangeSceneToFile(path);
        if (error == Error.Ok) return true;

        GD.PushError($"Не удалось открыть сцену {path}: {error}");
        return false;
    }
}
