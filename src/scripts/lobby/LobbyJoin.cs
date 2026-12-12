using System.Net;
using System.Net.Sockets;
using Godot;
using WizardBattle.Session;

public partial class LobbyJoin : CanvasLayer
{
    [Export] public string BackScenePath = "res://src/scenes/main/main.tscn";
    [Export] public string JoinLobbyScenePath = "res://src/scenes/lobby/lobby_waiting.tscn";

    private LobbyNetwork _network;
    private LineEdit _address;
    private LineEdit _port;
    private LineEdit _playerName;
    private Button _joinButton;
    private Button _cancelButton;
    private Label _status;

    public override void _Ready()
    {
        _network = GetNode<LobbyNetwork>("/root/LobbyNetwork");
        _address = GetNode<LineEdit>("%Address");
        _port = GetNode<LineEdit>("%Port");
        _playerName = GetNode<LineEdit>("%PlayerName");
        _joinButton = GetNode<Button>("%JoinLobbyButton");
        _cancelButton = GetNode<Button>("%CancelButton");
        _status = GetNode<Label>("%JoinStatus");

        _port.Text = LobbyNetwork.DefaultPort.ToString();
        _playerName.MaxLength = LobbyNetwork.MaxPlayerNameLength;
        _address.TextChanged += _ => UpdateForm();
        _port.TextChanged += _ => UpdateForm();
        _playerName.TextChanged += _ => UpdateForm();
        _joinButton.Pressed += Join;
        _cancelButton.Pressed += CancelJoin;
        GetNode<Button>("%BackButton").Pressed += () => ChangeScene(BackScenePath);
        _network.JoinAccepted += OpenWaitingRoom;
        _network.JoinFailed += ShowFailure;
        UpdateForm();
    }

    public override void _ExitTree()
    {
        _network.JoinAccepted -= OpenWaitingRoom;
        _network.JoinFailed -= ShowFailure;
        if (_network.IsJoining) _network.DisconnectClient();
    }

    private void Join()
    {
        if (_joinButton.Disabled) return;

        if (!IPAddress.TryParse(_address.Text.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            ShowFailure("Введите IPv4-адрес хоста, например 192.168.1.15.");
            return;
        }

        if (!int.TryParse(_port.Text.Trim(), out int port) || port is < 1 or > 65535)
        {
            ShowFailure($"Введите порт от 1 до 65535. Стандартный - {LobbyNetwork.DefaultPort}.");
            return;
        }

        if (_network.Join(ip.ToString(), port, _playerName.Text.Trim()) != Error.Ok)
        {
            ShowFailure("Не удалось начать подключение.");
            return;
        }

        _status.Text = "Подключаемся…";
        UpdateForm();
    }

    private void CancelJoin()
    {
        _network.DisconnectClient();
        _status.Text = string.Empty;
        UpdateForm();
    }

    private void OpenWaitingRoom()
    {
        if (ChangeScene(JoinLobbyScenePath)) return;

        _network.DisconnectClient();
        GetNode<GameSession>("/root/GameSession").EndSession();
        ShowFailure("Не удалось открыть экран ожидания.");
    }

    private void ShowFailure(string message)
    {
        _status.Text = message;
        UpdateForm();
    }

    private void UpdateForm()
    {
        bool joining = _network.IsJoining;
        _address.Editable = _port.Editable = _playerName.Editable = !joining;
        _joinButton.Disabled = joining || string.IsNullOrWhiteSpace(_address.Text) ||
            string.IsNullOrWhiteSpace(_port.Text) || string.IsNullOrWhiteSpace(_playerName.Text);
        _cancelButton.Visible = joining;
    }

    private bool ChangeScene(string path)
    {
        var error = GetTree().ChangeSceneToFile(path);
        if (error == Error.Ok) return true;

        GD.PushError($"Не удалось открыть сцену {path}: {error}");
        return false;
    }
}
