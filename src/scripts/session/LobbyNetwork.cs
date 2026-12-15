using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Godot;

namespace WizardBattle.Session;

public partial class LobbyNetwork : Node
{
    public const int DefaultPort = 7000;
    public const int MaxPlayerNameLength = 32;
    private const int TransportPeerLimit = 4095;
    private const int ServerPeerId = 1;
    private ENetMultiplayerPeer _server;
    private ENetMultiplayerPeer _client;
    private GameSession _session;
    private Timer _joinTimeout;
    private string _pendingName;

    public bool IsHosting => _server != null;
    public bool IsJoining => _pendingName != null;
    public bool HasHostDisconnectNotice { get; private set; }
    public event Action JoinAccepted;
    public event Action<string> JoinFailed;
    public event Action HostDisconnected;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _joinTimeout = new Timer { OneShot = true, WaitTime = 10 };
        AddChild(_joinTimeout);
        _joinTimeout.Timeout += () => FailJoin("Хост не ответил вовремя.");
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += () => FailJoin("Не удалось связаться с хостом.");
        Multiplayer.ServerDisconnected += OnServerDisconnected;
        Multiplayer.PeerDisconnected += peerId => RemoveGuest((int)peerId);
    }

    private void RemoveGuest(int peerId)
    {
        if (_server == null || !_session.RemovePlayer(peerId)) return;

        // ENet может сообщить о нескольких отключениях за один опрос.
        Callable.From(() =>
        {
            if (_server != null) BroadcastPlayers(CreatePlayerSnapshot());
        }).CallDeferred();
    }

    public void DisconnectGuest(int peerId)
    {
        if (_server == null || !_session.Players.ContainsKey(peerId)) return;
        _server.DisconnectPeer(peerId);
        RemoveGuest(peerId);
    }

    public Error Join(string address, int port, string playerName)
    {
        if (_server != null || _client != null) return Error.AlreadyInUse;

        var client = new ENetMultiplayerPeer();
        var error = client.CreateClient(address, port);
        if (error != Error.Ok)
        {
            client.Dispose();
            return error;
        }

        _client = client;
        _pendingName = playerName;
        Multiplayer.MultiplayerPeer = client;
        _joinTimeout.Start();
        return Error.Ok;
    }

    public void DisconnectClient()
    {
        if (_client == null) return;

        var client = _client;
        _client = null;
        _pendingName = null;
        _joinTimeout.Stop();
        Multiplayer.MultiplayerPeer = null;
        client.Close();
        client.Dispose();
    }

    private void OnConnectedToServer()
    {
        if (IsJoining && RpcId(ServerPeerId, MethodName.RequestJoin, _pendingName) != Error.Ok)
            FailJoin("Не удалось отправить запрос на вход.");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestJoin(string playerName)
    {
        if (_server == null) return;

        int peerId = Multiplayer.GetRemoteSenderId();
        if (peerId <= ServerPeerId || _session.Players.ContainsKey(peerId)) return;

        playerName = playerName.Trim();
        string refusal = null;
        if (!_session.IsHost || _session.MatchSettings != null)
            refusal = "Комната закрыта.";
        else if (playerName.Length is 0 or > MaxPlayerNameLength || playerName.Any(char.IsControl))
            refusal = "Недопустимое имя игрока.";
        else if (!_session.TryAddPlayer(peerId, playerName))
            refusal = "В комнате нет свободных мест.";

        if (refusal != null)
        {
            RpcId(peerId, MethodName.RejectJoin, refusal);
            return;
        }

        var players = CreatePlayerSnapshot();
        if (RpcId(peerId, MethodName.AcceptJoin, players) != Error.Ok)
        {
            _session.RemovePlayer(peerId);
            return;
        }

        BroadcastPlayers(players, exceptPeerId: peerId);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AcceptJoin(Godot.Collections.Dictionary<int, string> players)
    {
        if (!IsJoining) return;

        _pendingName = null;
        _joinTimeout.Stop();
        _session.BeginPlayerWaiting();
        _session.ApplyPlayerSnapshot(players);
        JoinAccepted?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncPlayers(Godot.Collections.Dictionary<int, string> players)
    {
        if (_client != null && !IsJoining && !_session.IsHost)
            _session.ApplyPlayerSnapshot(players);
    }

    private Godot.Collections.Dictionary<int, string> CreatePlayerSnapshot()
    {
        var players = new Godot.Collections.Dictionary<int, string>();
        foreach (var (id, name) in _session.Players)
            players.Add(id, name);

        return players;
    }

    private void BroadcastPlayers(Godot.Collections.Dictionary<int, string> players, int exceptPeerId = 0)
    {
        foreach (int peerId in players.Keys)
        {
            if (peerId != exceptPeerId)
                RpcId(peerId, MethodName.SyncPlayers, players);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RejectJoin(string reason) => FailJoin(reason);

    private void FailJoin(string reason)
    {
        if (!IsJoining) return;

        DisconnectClient();
        JoinFailed?.Invoke(reason);
    }

    private void OnServerDisconnected()
    {
        if (IsJoining)
        {
            FailJoin("Связь с хостом потеряна.");
            return;
        }

        if (_client == null) return;
        DisconnectClient();
        _session.EndSession();
        HasHostDisconnectNotice = true;
        HostDisconnected?.Invoke();
    }

    public bool TakeHostDisconnectNotice()
    {
        bool showNotice = HasHostDisconnectNotice;
        HasHostDisconnectNotice = false;
        return showNotice;
    }

    public Error StartHosting()
    {
        if (_server != null) return Error.Ok;
        if (_client != null) return Error.AlreadyInUse;

        var server = new ENetMultiplayerPeer();
        // Лимит допущенных игроков задаётся отдельно и может меняться в открытом лобби.
        var error = server.CreateServer(DefaultPort, TransportPeerLimit);
        if (error != Error.Ok)
        {
            server.Dispose();
            return error;
        }

        _server = server;
        Multiplayer.MultiplayerPeer = server;
        return Error.Ok;
    }

    public void StopHosting()
    {
        if (_server == null) return;

        var server = _server;
        _server = null;
        if (Multiplayer.MultiplayerPeer == server)
            Multiplayer.MultiplayerPeer = null;
        server.Close();
        server.Dispose();
    }

    public static string[] GetLocalEndpoints()
    {
        var addressPriorities = GetLanAddressPriorities();
        var addresses = IP.GetLocalAddresses()
            .Where(address => IPAddress.TryParse(address, out var ip) &&
                ip.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(address => addressPriorities.GetValueOrDefault(address, 2))
            .ThenBy(address => address, StringComparer.Ordinal)
            .ToArray();

        if (addresses.Length == 0) addresses = new[] { "127.0.0.1" };
        return addresses.Select(address => $"{address}:{DefaultPort}").ToArray();
    }

    /// <summary>
    /// Получить приоритеты локальных адресов для сортировки по "полезности" адреса пользователю
    /// </summary>
    private static Dictionary<string, int> GetLanAddressPriorities()
    {
        var priorities = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is not (NetworkInterfaceType.Wireless80211
                    or NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
                    or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.FastEthernetT))
                continue;

            var properties = adapter.GetIPProperties();
            // Шлюз помогает отличить обычное подключение от локального виртуального моста.
            int priority = properties.GatewayAddresses.Any(gateway =>
                gateway.Address.AddressFamily == AddressFamily.InterNetwork &&
                !gateway.Address.Equals(IPAddress.Any)) ? 0 : 1;

            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                var address = unicast.Address.ToString();
                priorities[address] = Math.Min(priority, priorities.GetValueOrDefault(address, 2));
            }
        }

        return priorities;
    }
}
