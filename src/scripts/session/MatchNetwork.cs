using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using System.Text.Json;
using WizardBattle.Game;

namespace WizardBattle.Session;

// Autoload остаётся доступен, пока одна сцена уже выгружена, а следующая ещё не готова.
public partial class MatchNetwork : Node
{
    private const int HostId = 1;
    private const string MatchPath = "res://src/scenes/game/match.tscn";
    private const string ResultsPath = "res://src/scenes/game/match_results.tscn";
    private const string MenuPath = "res://src/scenes/main/main.tscn";

    private GameSession _session;
    private LobbyNetwork _lobby;
    private readonly HashSet<int> _pending = new();
    private readonly Timer _loadTimeout = new() { OneShot = true, WaitTime = 20 };
    private readonly Timer _closeTimeout = new() { OneShot = true, WaitTime = 3 };
    private string _notice;
    private bool _closing;
    private bool _sceneReady;
    private bool _waitingForArena;
    public bool IsLoading { get; private set; }
    public bool AreScenesReady { get; private set; }
    public MatchSnapshot FinalSnapshot { get; private set; }
    public int LocalPlayerId { get; private set; }
    public event Action AllScenesReady;
    public event Action AllArenasReady;
    public event Action<MatchSnapshot> SnapshotReceived;
    public event Action<int, int, Vector2I> MoveRequested;
    public event Action<bool> MoveResolved;
    public event Action<int, int> EndTurnRequested;
    public event Action<bool> EndTurnResolved;
    public event Action<int, int, string, Vector2I> ChallengeRequested;
    public event Action<int, string, string, bool> AnswerReceived;
    public event Action<CastOutcome> CastResolved;
    public event Action<InventoryWordData[]> InventoryReceived;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _lobby = GetNode<LobbyNetwork>("/root/LobbyNetwork");
        AddChild(_loadTimeout);
        AddChild(_closeTimeout);
        _loadTimeout.Timeout += OnLoadTimeout;
        _closeTimeout.Timeout += LeaveMatch;
        _session.PlayersChanged += OnPlayersChanged;
        _lobby.HostDisconnected += OnHostDisconnected;
    }

    public Error StartMatch()
    {
        if (!_lobby.IsHosting || !_session.IsHost || _session.Draft == null ||
            _session.MatchSettings != null || _closing || IsLoading || AreScenesReady)
            return Error.Unavailable;

        // Смена сцены выполняется в конце кадра. При ошибке лобби остаётся открытым.
        var error = GetTree().ChangeSceneToFile(MatchPath);
        if (error != Error.Ok) return error;

        _session.StartMatch();
        IsLoading = true;
        _pending.UnionWith(_session.Players.Keys);
        if (_pending.Count > 0) _loadTimeout.Start();
        SendToPlayers(MethodName.LoadMatch);
        return Error.Ok;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void LoadMatch()
    {
        if (_session.IsHost || _closing || IsLoading || AreScenesReady ||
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
        FailMatch();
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
        if (!_lobby.IsHosting) return;
        if (_closing || FinalSnapshot != null)
        {
            _pending.RemoveWhere(id => !_session.Players.ContainsKey(id));
            if (_closing && _pending.Count == 0) Callable.From(LeaveMatch).CallDeferred();
            return;
        }
        if (!IsLoading && !_waitingForArena) return;
        if (_session.Players.Count == 0)
        {
            FailMatch("Все игроки покинули комнату во время загрузки.");
            return;
        }
        _pending.RemoveWhere(id => id != HostId && !_session.Players.ContainsKey(id));
        if (_waitingForArena)
            Callable.From(TryStartTurns).CallDeferred();
        else
            Callable.From(TryFinishLoading).CallDeferred();
    }

    private void OnLoadTimeout()
    {
        if (!_lobby.IsHosting || (!IsLoading && !_waitingForArena) || _closing) return;
        if (_pending.Contains(HostId))
        {
            FailMatch("Хост не успел подготовить арену.");
            return;
        }
        foreach (var id in _pending.ToArray())
        {
            GD.PushWarning($"Игрок {id} не подтвердил загрузку матча.");
            _lobby.DisconnectGuest(id);
        }
    }

    private void SendToPlayer(int id, StringName method, params Variant[] args)
    {
        if (!_lobby.IsHosting || !_session.Players.ContainsKey(id)) return;
        var error = RpcId(id, method, args);
        if (error == Error.Ok) return;

        GD.PushWarning($"Не удалось отправить {method} игроку {id}: {error}.");
        _lobby.DisconnectGuest(id);
    }

    private void SendToPlayers(StringName method, params Variant[] args)
    {
        foreach (var id in _session.Players.Keys.ToArray())
            SendToPlayer(id, method, args);
    }

    private void TryFinishLoading()
    {
        if (_closing || !IsLoading || !_sceneReady || _pending.Count != 0) return;
        _loadTimeout.Stop();

        SendToPlayers(MethodName.FinishLoading);
        FinishLoading();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void FinishLoading()
    {
        if (_closing || !IsLoading || !_sceneReady) return;
        IsLoading = false;
        AreScenesReady = true;
        if (_lobby.IsHosting && _session.Players.Count > 0)
        {
            // Сцены загружены. Теперь ждём первый кадр с картой и магами.
            _waitingForArena = true;
            _pending.UnionWith(_session.Players.Keys);
            _pending.Add(HostId);
            _loadTimeout.Start();
        }
        AllScenesReady?.Invoke();
    }

    public void ArenaReady()
    {
        if (!AreScenesReady || _closing) return;
        if (_session.IsHost)
        {
            _pending.Remove(HostId);
            TryStartTurns();
        }
        else if (RpcId(HostId, MethodName.ConfirmArenaReady) != Error.Ok)
            Callable.From(LeaveMatch).CallDeferred();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ConfirmArenaReady()
    {
        if (!_waitingForArena || !_pending.Remove(Multiplayer.GetRemoteSenderId())) return;
        TryStartTurns();
    }

    private void TryStartTurns()
    {
        if (!_waitingForArena || _closing || _pending.Count != 0) return;
        _waitingForArena = false;
        _loadTimeout.Stop();
        AllArenasReady?.Invoke();
    }

    public void SendSnapshot(MatchSnapshot snapshot)
    {
        if (!_lobby.IsHosting || !AreScenesReady) return;
        SendToPlayers(MethodName.ReceiveSnapshot, JsonSerializer.Serialize(snapshot));
    }

    public void ShowResults(MatchSnapshot snapshot, int localPlayerId)
    {
        if (FinalSnapshot != null || _closing) return;
        FinalSnapshot = snapshot;
        LocalPlayerId = localPlayerId;
        if (_lobby.IsHosting)
        {
            _pending.UnionWith(_session.Players.Keys);
            SendSnapshot(snapshot);
        }
        else if (!_session.IsHost)
        {
            var error = RpcId(HostId, MethodName.ConfirmResults);
            if (error != Error.Ok)
                GD.PushWarning($"Не удалось подтвердить получение результатов матча: {error}.");
        }

        AreScenesReady = false;
        Callable.From(OpenResults).CallDeferred();
    }

    private void OpenResults()
    {
        if (FinalSnapshot == null) return;
        if (GetTree().ChangeSceneToFile(ResultsPath) != Error.Ok)
        {
            _notice = "Не удалось открыть результаты матча.";
            LeaveMatch();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ConfirmResults()
    {
        if (!_lobby.IsHosting || FinalSnapshot == null || !_pending.Remove(Multiplayer.GetRemoteSenderId())) return;
        if (_closing && _pending.Count == 0) Callable.From(LeaveMatch).CallDeferred();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveSnapshot(string json)
    {
        if (_session.IsHost || !AreScenesReady) return;

        try
        {
            var snapshot = JsonSerializer.Deserialize<MatchSnapshot>(json);
            if (snapshot?.Settings == null || snapshot.Turn == null ||
                snapshot.Wizards == null || snapshot.Pickups == null)
                throw new JsonException("Неполное состояние матча.");

            SnapshotReceived?.Invoke(snapshot);
        }
        catch (JsonException exception)
        {
            GD.PushError($"Ошибка чтения состояния матча: {exception.Message}");
            Callable.From(LeaveMatch).CallDeferred();
        }
    }

    public Error RequestEndTurn(int round)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveEndTurn, round);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveEndTurn(int round)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        EndTurnRequested?.Invoke(playerId, round);
    }

    public void SendEndTurnResult(int playerId, bool accepted)
    {
        if (AreScenesReady)
            SendToPlayer(playerId, MethodName.ReceiveEndTurnResult, accepted);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveEndTurnResult(bool accepted)
    {
        if (!_session.IsHost && AreScenesReady)
            EndTurnResolved?.Invoke(accepted);
    }

    public Error RequestMove(int round, Vector2I target)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveMove, round, target);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMove(int round, Vector2I target)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        MoveRequested?.Invoke(playerId, round, target);
    }

    public void SendMoveResult(int playerId, bool accepted)
    {
        if (!AreScenesReady) return;
        SendToPlayer(playerId, MethodName.ReceiveMoveResult, accepted);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveMoveResult(bool accepted)
    {
        if (!_session.IsHost && AreScenesReady)
            MoveResolved?.Invoke(accepted);
    }

    public Error RequestChallenge(int round, string challengeId, Vector2I target)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveChallenge, round, challengeId, target);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveChallenge(int round, string challengeId, Vector2I target)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        ChallengeRequested?.Invoke(playerId, round, challengeId, target);
    }

    public Error SendAnswer(string challengeId, string sentence, bool submit)
    {
        if (_session.IsHost || !AreScenesReady) return Error.Unavailable;
        return RpcId(HostId, MethodName.ReceiveAnswer, challengeId, sentence, submit);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveAnswer(string challengeId, string sentence, bool submit)
    {
        int playerId = Multiplayer.GetRemoteSenderId();
        if (!_lobby.IsHosting || !AreScenesReady || !_session.Players.ContainsKey(playerId)) return;
        AnswerReceived?.Invoke(playerId, challengeId, sentence, submit);
    }

    public void SendCastResult(int playerId, CastOutcome outcome)
    {
        if (!AreScenesReady) return;
        SendToPlayer(playerId, MethodName.ReceiveCastResult, (int)outcome);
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
        if (!AreScenesReady) return;
        SendToPlayer(playerId, MethodName.ReceiveInventory, JsonSerializer.Serialize(inventory));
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

    public string TakeNotice()
    {
        var message = _notice;
        _notice = null;
        return message;
    }

    public void CloseEmptyMatch()
    {
        if (!_lobby.IsHosting || !AreScenesReady || _session.Players.Count != 0) return;
        _notice = "Все игроки отключились. Матч завершён.";
        LeaveMatch();
    }

    public void FailMatch(string message = "Не удалось загрузить арену. Матч отменён.")
    {
        if (_closing) return;
        _closing = true;
        _waitingForArena = false;
        _notice = message;
        _loadTimeout.Stop();
        AreScenesReady = false;
        IsLoading = false;

        if (_lobby.IsHosting && _session.Players.Count > 0)
        {
            // Закрываем комнату после подтверждений или по тайм-ауту.
            _pending.Clear();
            _pending.UnionWith(_session.Players.Keys);
            _closeTimeout.Start();
            SendToPlayers(MethodName.MatchFailed, message);
        }
        else
            Callable.From(LeaveMatch).CallDeferred();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void MatchFailed(string message)
    {
        if (_session.IsHost || (!IsLoading && !AreScenesReady)) return;
        _notice = message;
        _closing = true;
        IsLoading = false;
        AreScenesReady = false;
        _closeTimeout.Start();
        if (RpcId(HostId, MethodName.ConfirmFailure) != Error.Ok)
            Callable.From(LeaveMatch).CallDeferred();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ConfirmFailure()
    {
        if (!_lobby.IsHosting || !_closing) return;
        if (_pending.Remove(Multiplayer.GetRemoteSenderId()) && _pending.Count == 0)
            Callable.From(LeaveMatch).CallDeferred();
    }

    private void OnHostDisconnected()
    {
        if (FinalSnapshot != null)
        {
            // После получения итогов каждый игрок закрывает таблицу самостоятельно.
            _lobby.TakeHostDisconnectNotice();
            return;
        }
        if (IsLoading || AreScenesReady || _closing)
            Callable.From(LeaveMatch).CallDeferred();
    }

    public void LeaveMatch()
    {
        if (!IsLoading && !AreScenesReady && !_closing && FinalSnapshot == null) return;
        // Если хост вышел первым, даём клиентам до трёх секунд на получение итогов.
        if (FinalSnapshot != null && !_closing && _pending.Count > 0)
        {
            _closing = true;
            _closeTimeout.Start();
            return;
        }

        FinalSnapshot = null;
        LocalPlayerId = 0;
        _loadTimeout.Stop();
        _closeTimeout.Stop();
        _closing = false;
        IsLoading = false;
        AreScenesReady = false;
        _sceneReady = false;
        _waitingForArena = false;
        _pending.Clear();
        _lobby.StopHosting();
        _lobby.DisconnectClient();
        _session.EndSession();
        GetTree().ChangeSceneToFile(MenuPath);
    }
}
