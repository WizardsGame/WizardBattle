using Godot;
using WizardBattle.Session;

public partial class LobbyWaiting : CanvasLayer
{
    [Export] public string MainMenuScenePath = "res://src/scenes/main/main.tscn";

    private GameSession _session;
    private LobbyNetwork _network;
    private ItemList _players;
    private SpinBox _playerSpeed;
    private SpinBox _timePerTurn;
    private SpinBox _timeToWrite;
    private SpinBox _maxRound;
    private SpinBox _maxPlayer;
    private Button _startButton;
    private Label _hostStatus;
    private Button _retryHostingButton;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _network = GetNode<LobbyNetwork>("/root/LobbyNetwork");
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
            _hostStatus = GetNode<Label>("%HostStatus");
            _retryHostingButton = GetNode<Button>("%RetryHostingButton");
            _retryHostingButton.Pressed += OpenRoom;
            if (_session.Draft != null)
                OpenRoom();
        }

        _session.PlayersChanged += RenderPlayers;
        _network.HostDisconnected += OnHostDisconnected;
        RenderPlayers();
        if (_network.HasHostDisconnectNotice)
            Callable.From(OnHostDisconnected).CallDeferred();
    }

    public override void _ExitTree()
    {
        if (_session != null) _session.PlayersChanged -= RenderPlayers;
        _network.HostDisconnected -= OnHostDisconnected;
    }

    private void OpenRoom()
    {
        var error = _network.StartHosting();
        bool opened = error == Error.Ok;
        _retryHostingButton.Visible = !opened;
        _startButton.Disabled = !opened;
        _hostStatus.Text = opened
            ? $"Адрес комнаты: {string.Join(", ", LobbyNetwork.GetLocalEndpoints())}"
            : $"Не удалось открыть комнату на порту {LobbyNetwork.DefaultPort}/UDP. Проверьте, свободен ли порт, и повторите попытку.";

        if (!opened)
            GD.PushWarning($"Не удалось запустить ENet на порту {LobbyNetwork.DefaultPort}: {error}");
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
        if (_session.Players.Count == 0)
        {
            int hint = _players.AddItem("Пока нет игроков", selectable: false);
            _players.SetItemDisabled(hint, true);
        }

        foreach (var name in _session.Players.Values)
            _players.AddItem(name);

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
        if (_startButton.Disabled || !_session.IsHost || _session.Draft is null || !UpdateSettings()) return;

        var error = GetNode<MatchNetwork>("/root/MatchNetwork").StartMatch();
        if (error != Error.Ok)
        {
            _hostStatus.Text = "Не удалось запустить матч. Попробуйте ещё раз.";
            GD.PushError($"Не удалось запустить матч: {error}");
        }
    }

    private void ReturnToMainMenu()
    {
        if (ChangeScene(MainMenuScenePath))
        {
            _network.StopHosting();
            _network.DisconnectClient();
            _session.EndSession();
        }
    }

    private void OnHostDisconnected() => ChangeScene(MainMenuScenePath);

    private bool ChangeScene(string path)
    {
        var error = GetTree().ChangeSceneToFile(path);
        if (error == Error.Ok) return true;

        GD.PushError($"Не удалось открыть сцену {path}: {error}");
        return false;
    }
}
