using System;
using System.Collections.Generic;
using Godot;
using System.Text.Json;
using WizardBattle.Game;

namespace WizardBattle.Session;

// Autoload остаётся доступен, пока одна сцена уже выгружена, а следующая ещё не готова.
public partial class MatchNetwork : Node
{
    private const int HostId = 1;
    private const string MatchPath = "res://src/scenes/game/match.tscn";
    private const string MenuPath = "res://src/scenes/main/main.tscn";

    private GameSession _session;
    private LobbyNetwork _lobby;
    private readonly HashSet<int> _pending = new();
    private bool _sceneReady;
    public bool IsLoading { get; private set; }
    public bool AreScenesReady { get; private set; }
    public event Action AllScenesReady;
    public event Action<MatchSnapshot> SnapshotReceived;
    public event Action<int, Vector2I> MoveRequested;
    public event Action<bool> MoveResolved;
    public event Action<int, CastRequest> CastRequested;
    public event Action<CastOutcome> CastResolved;
    public event Action<InventoryWordData[]> InventoryReceived;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _lobby = GetNode<LobbyNetwork>("/root/LobbyNetwork");
        _session.PlayersChanged += OnPlayersChanged;
        _lobby.HostDisconnected += OnHostDisconnected;
    }

    public Error StartMatch()
    {
        if (!_lobby.IsHosting || !_session.IsHost || _session.Draft == null ||
            _session.MatchSettings != null || IsLoading || AreScenesReady)
            return Error.Unavailable;

        // Смена сцены выполняется в конце кадра. При ошибке лобби остаётся открытым.
        var error = GetTree().ChangeSceneToFile(MatchPath);
        if (error != Error.Ok) return error;

        _session.StartMatch();
        IsLoading = true;
        _pending.UnionWith(_session.Players.Keys);
        SendToPlayers(MethodName.LoadMatch);
        return Error.Ok;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void LoadMatch()
    {
        if (_session.IsHost || IsLoading || AreScenesReady ||
            !_session.Players.ContainsKey(Multiplayer.GetUniqueId())) return;

        IsLoading = true;
        // AcceptJoin и LoadMatch могут прийти в одном кадре.
        if (GetTree().CurrentScene == null)
            GetTree().Connect(SceneTree.SignalName.SceneChanged, Callable.From(OpenClientScene),
                (uint)ConnectFlags.OneShot);
        else
            OpenClientScene();
    }

    private void OpenClientScene()
    {
        if (!IsLoading || _session.IsHost) return;

        var error = GetTree().ChangeSceneToFile(MatchPath);
        if (error == Error.Ok) return;
        GD.PushError($"Не удалось открыть сцену матча: {error}");
        LeaveMatch();
    }

    public void SceneReady()
    {
        if (!IsLoading || _sceneReady || _lobby.HasHostDisconnectNotice) return;
        _sceneReady = true;
        if (_lobby.IsHosting)
            TryFinishLoading();
        else if (RpcId(HostId, MethodName.ConfirmReady) != Error.Ok)
            Callable.From(LeaveMatch).CallDeferred();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ConfirmReady()
    {
        if (!_lobby.IsHosting || !IsLoading || !_pending.Remove(Multiplayer.GetRemoteSenderId())) return;
        TryFinishLoading();
    }

    private void OnPlayersChanged()
    {
        if (!_lobby.IsHosting || !IsLoading) return;
        _pending.RemoveWhere(id => !_session.Players.ContainsKey(id));
        TryFinishLoading();
    }

    private void SendToPlayers(StringName method, params Variant[] args)
    {
        foreach (var id in _session.Players.Keys)
        {
            if (RpcId(id, method, args) == Error.Ok) continue;
            GD.PushWarning($"Не удалось отправить {method} игроку {id}.");
            Multiplayer.MultiplayerPeer.DisconnectPeer(id);
        }
    }

    private void TryFinishLoading()
    {
        if (!_sceneReady || _pending.Count != 0) return;

        SendToPlayers(MethodName.FinishLoading);
        FinishLoading();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void FinishLoading()
    {
        if (!IsLoading || !_sceneReady) return;
        IsLoading = false;
        AreScenesReady = true;
        AllScenesReady?.Invoke();
    }

    public void SendSnapshot(MatchSnapshot snapshot)
    {
        if (!_lobby.IsHosting || !AreScenesReady) return;
        SendToPlayers(MethodName.ReceiveSnapshot, JsonSerializer.Serialize(snapshot));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveSnapshot(string json)
    {
        if (_session.IsHost || !AreScenesReady) return;

        try
        {
            var snapshot = JsonSerializer.Deserialize<MatchSnapshot>(json);
            if (snapshot?.Settings == null || snapshot.Wizards == null || snapshot.Pickups == null)
                throw new JsonException("Неполное состояние матча.");

            SnapshotReceived?.Invoke(snapshot);
        }
        catch (JsonException exception)
        {
            GD.PushError($"Ошибка чтения состояния матча: {exception.Message}");
            Callable.From(LeaveMatch).CallDeferred();
        }
    }

    public Error RequestMove(Vector2I target)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveMove, target);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMove(Vector2I target)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        MoveRequested?.Invoke(playerId, target);
    }

    public void SendMoveResult(int playerId, bool accepted)
    {
        if (!_lobby.IsHosting || !AreScenesReady) return;
        RpcId(playerId, MethodName.ReceiveMoveResult, accepted);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMoveResult(bool accepted)
    {
        if (!_session.IsHost && AreScenesReady)
            MoveResolved?.Invoke(accepted);
    }

    public Error RequestCast(CastRequest request)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveCast, request.ChallengeId, request.SubmittedSentence, request.TargetCell);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveCast(string challengeId, string sentence, Vector2I target)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        CastRequested?.Invoke(playerId, new CastRequest(challengeId, sentence, target));
    }

    public void SendCastResult(int playerId, CastOutcome outcome)
    {
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        RpcId(playerId, MethodName.ReceiveCastResult, (int)outcome);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveCastResult(int outcome)
    {
        if (!_session.IsHost && AreScenesReady)
            CastResolved?.Invoke((CastOutcome)outcome);
    }

    // Варианты заданий видит только владелец слова.
    public void SendInventory(int playerId, IEnumerable<InventoryWordData> inventory)
    {
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        RpcId(playerId, MethodName.ReceiveInventory, JsonSerializer.Serialize(inventory));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveInventory(string json)
    {
        if (_session.IsHost || !AreScenesReady) return;
        try
        {
            var inventory = JsonSerializer.Deserialize<InventoryWordData[]>(json)
                ?? throw new JsonException("Отсутствует инвентарь.");
            InventoryReceived?.Invoke(inventory);
        }
        catch (JsonException exception)
        {
            GD.PushError($"Ошибка чтения инвентаря: {exception.Message}");
            Callable.From(LeaveMatch).CallDeferred();
        }
    }

    private void OnHostDisconnected()
    {
        if (IsLoading || AreScenesReady)
            Callable.From(LeaveMatch).CallDeferred();
    }

    public void LeaveMatch()
    {
        if (!IsLoading && !AreScenesReady) return;

        IsLoading = false;
        AreScenesReady = false;
        _sceneReady = false;
        _pending.Clear();
        _lobby.StopHosting();
        _lobby.DisconnectClient();
        _session.EndSession();
        GetTree().ChangeSceneToFile(MenuPath);
    }
}
