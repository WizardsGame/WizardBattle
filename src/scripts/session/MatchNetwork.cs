using System;
using System.Collections.Generic;
using Godot;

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

    private void SendToPlayers(StringName method)
    {
        foreach (var id in _session.Players.Keys)
        {
            if (RpcId(id, method) == Error.Ok) continue;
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
