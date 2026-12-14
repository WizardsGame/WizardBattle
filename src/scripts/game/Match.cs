using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WizardBattle.Maps;
using WizardBattle.Session;

namespace WizardBattle.Game;

public enum InputMode
{
    Default, // Ожидание выбора
    SelectingDestination, // Игрок выбрал себя, ждём клетку куда переместиться
    SpellPreview, // Показываем доступные цели до нажатия «Заклинание»
    CastingSpell // Ждём цель заклинания
}

public partial class Match : Node2D
{
    // При запуске без гостей оставляем локальный режим для тестирования.
    private int _localPlayerId = 1;
    private GameSession _session;
    private bool _isOffline;
    private bool IsSpectator => _localWizard == null;
    private bool IsMyTurn => !IsSpectator && _snapshot.Turn.ActivePlayerId == _localPlayerId;
    private bool CanAct => IsMyTurn && !_actionPending && _snapshot.Turn.WriteSecondsLeft == null;
    private bool CanMove => CanAct && !_snapshot.Turn.HasMoved;
    private bool CanCast => CanAct && !_snapshot.Turn.HasCast;

    [Export]
    public MapView World { get; set; }

    [Export]
    public string[] ArenaPaths { get; set; } = new[]
    {
        "res://src/maps/arena_open.json",
        "res://src/maps/arena_corridors.json",
        "res://src/maps/arena_divided.json"
    };

    private InputMode _inputMode = InputMode.Default;

    // -1 - случайная арена
    [Export]
    public int ArenaIndex { get; set; } = -1;

    public MapData CurrentMap { get; private set; }

    [Export] public SpellRegistry Registry { get; set; }

    [Export] public PackedScene WizardScene { get; set; }

    private MatchNetwork _network;
    private MatchController _controller;
    private readonly Dictionary<int, Wizard> _wizardViews = new();
    private WizardSnapshot _localWizard;
    private MovementRange _movement;
    private MatchSnapshot _snapshot;
    private bool _actionPending;
    private SubViewportContainer _worldViewportContainer;
    private ArenaCamera _arenaCamera;
    private MatchLeftPanel _leftPanel;
    private ModalLayer _castModal;
    private string _pendingWord;
    private SpellOption _pendingOption;
    private HashSet<Vector2I> _spellTargets;
    private readonly System.Diagnostics.Stopwatch _sinceSnapshot = new();
    private (int Turn, int? Write)? _displayedTime;
    private InventoryWordData[] _displayedWords = [];
    private readonly Dictionary<Vector2I, WordPickup> _pickups = new();

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _network = GetNode<MatchNetwork>("/root/MatchNetwork");
        _worldViewportContainer = GetNode<SubViewportContainer>("%WorldViewportContainer");
        _arenaCamera = GetNode<ArenaCamera>("%ArenaCamera");
        _leftPanel = GetNode<MatchLeftPanel>("%LeftPanel");
        _castModal = GetNode<ModalLayer>("HUD/ModalLayer");

        World.CellClicked += OnWorldCellClicked;
        World.CellHovered += OnWorldCellHovered;
        _worldViewportContainer.MouseExited += () => OnWorldCellHovered(default, false);
        _leftPanel.MovementRequested += OnMovementRequested;
        _leftPanel.OptionSelected += OnOptionSelected;
        _leftPanel.SelectionCleared += () =>
        {
            if (CanAct && _inputMode is InputMode.SpellPreview or InputMode.CastingSpell)
                ChangeInputMode(InputMode.Default);
        };
        _leftPanel.SpellRequested += OnSpellRequested;
        _leftPanel.EndTurnRequested += RequestEndTurn;
        _castModal.AnswerChanged += SendAnswer;

        GetNode<Button>("%LeaveMatch").Pressed += _network.LeaveMatch;
        if (!_network.IsLoading)
        {
            StartArena();
            return;
        }

        GetNode<Control>("%ScreenLayout").Hide();
        GetNode<Control>("%MatchLoading").Show();
        _network.AllScenesReady += StartArena;
        _network.AllArenasReady += StartTurns;
        _network.SnapshotReceived += ApplySnapshot;
        _network.MoveRequested += OnMoveRequested;
        _network.MoveResolved += OnMoveResolved;
        _network.EndTurnRequested += OnEndTurnRequested;
        _network.EndTurnResolved += OnEndTurnResolved;
        _network.ChallengeRequested += OnChallengeRequested;
        _network.AnswerReceived += OnAnswerReceived;
        _network.CastResolved += OnCastResolved;
        _network.InventoryReceived += RenderInventory;
        _network.SceneReady();
    }

    public override void _ExitTree()
    {
        _session.PlayersChanged -= OnPlayersChanged;
        _network.AllScenesReady -= StartArena;
        _network.AllArenasReady -= StartTurns;
        _network.SnapshotReceived -= ApplySnapshot;
        _network.MoveRequested -= OnMoveRequested;
        _network.MoveResolved -= OnMoveResolved;
        _network.EndTurnRequested -= OnEndTurnRequested;
        _network.EndTurnResolved -= OnEndTurnResolved;
        _network.ChallengeRequested -= OnChallengeRequested;
        _network.AnswerReceived -= OnAnswerReceived;
        _network.CastResolved -= OnCastResolved;
        _network.InventoryReceived -= RenderInventory;
    }

    private void StartArena()
    {
        try
        {
            if (!_session.IsHost)
            {
                _localPlayerId = Multiplayer.GetUniqueId();
                Registry.Build();
                GetNode<Label>("%LoadingStatus").Text = "Ожидаем карту от хоста…";
                return;
            }

            _isOffline = _session.Players.Count == 0;
            var players = _isOffline
                ? new Dictionary<int, string> { [_localPlayerId] = "Игрок" }
                : _session.Players;
            _controller = new MatchController(MatchController.LoadArena(ArenaPaths, ArenaIndex),
                players, _session.MatchSettings ?? _session.Settings, Registry, _session.Lesson);
            if (!_isOffline) _session.PlayersChanged += OnPlayersChanged;
            PublishState();
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
    }

    private void StartTurns()
    {
        _controller.StartTurns();
        PublishState();
    }

    private void OnArenaRendered()
    {
        if (!IsInsideTree()) return;
        if (_isOffline) StartTurns();
        else _network.ArenaReady();
    }

    private void OnPlayersChanged()
    {
        if (!_network.AreScenesReady) return;
        int? cancelledCaster = _controller.OnPlayersChanged();
        // Игрок мог отключиться прямо во время рассылки снимка.
        Callable.From(() => RefreshPlayers(cancelledCaster)).CallDeferred();
    }

    private void RefreshPlayers(int? cancelledCaster)
    {
        if (!IsInsideTree() || !_network.AreScenesReady) return;
        if (_session.Players.Count == 0)
        {
            _network.CloseEmptyMatch();
            return;
        }
        // Уход игрока меняет список даже во время чужого хода.
        PublishState();
        if (cancelledCaster is int playerId)
            _network.SendCastResult(playerId, CastOutcome.TargetLost);
    }

    public override void _Process(double delta)
    {
        if (_snapshot == null || _snapshot.Turn.ActivePlayerId == null) return;
        if (_controller != null && (_isOffline || _network.AreScenesReady))
        {
            var turns = _controller.Turns;
            if (turns.IsWriting && turns.WriteSecondsLeft <= 0)
                ResolveChallenge();
            else if (_controller.TryExpireTurn())
                PublishState();
        }
        UpdateClock();
    }

    // Между снимками HUD отсчитывает время локально. Только хост завершает ход или ввод.
    private void UpdateClock()
    {
        var turn = _snapshot.Turn;
        double elapsed = _sinceSnapshot.Elapsed.TotalSeconds;
        int? write = turn.WriteSecondsLeft is double left ? (int)Math.Ceiling(Math.Max(0, left - elapsed)) : null;
        int remaining = (int)Math.Ceiling(Math.Max(0, turn.TurnSecondsLeft - (write == null ? elapsed : 0)));
        if (_displayedTime == (remaining, write)) return;

        _displayedTime = (remaining, write);
        _leftPanel.SetTime(remaining, write);
        if (_castModal.Visible && write is int seconds)
            _castModal.SetTime(seconds, _snapshot.Settings.TimeToWrite);
    }

    private void PublishState()
    {
        var snapshot = _controller.CreateSnapshot();
        ApplySnapshot(snapshot);
        if (!_isOffline && snapshot.Result == null) _network.SendSnapshot(snapshot);
    }

    private void ApplySnapshot(MatchSnapshot snapshot)
    {
        if (snapshot.Result != null)
        {
            _snapshot = snapshot;
            ChangeInputMode(InputMode.Default);
            _network.ShowResults(snapshot, _localPlayerId);
            return;
        }

        try
        {
            if (CurrentMap == null)
            {
                // Путь к файлу выбираем только из локального списка арен.
                var loader = new MapLoader();
                CurrentMap = _controller?.Map ?? ArenaPaths.Select(loader.Load)
                    .FirstOrDefault(map => map.Id == snapshot.ArenaId)
                    ?? throw new InvalidOperationException($"Нет арены {snapshot.ArenaId}.");

                _session.ApplyMatchSettings(snapshot.Settings);
                World.Render(CurrentMap);
            }

            bool firstSnapshot = _snapshot == null;
            RenderState(snapshot);
            GetNode<Control>("%MatchLoading").Hide();
            GetNode<Control>("%ScreenLayout").Show();
            if (firstSnapshot)
            {
                // В headless-режиме нет отрисовки, достаточно завершить обработку кадра.
                if (DisplayServer.GetName() == "headless")
                    GetTree().Connect(SceneTree.SignalName.ProcessFrame, Callable.From(OnArenaRendered),
                        (uint)ConnectFlags.OneShot);
                else
                    RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
                        Callable.From(OnArenaRendered), (uint)ConnectFlags.OneShot);
            }
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
    }

    private void ShowLoadError(Exception exception)
    {
        GetNode<Control>("%ScreenLayout").Hide();
        GetNode<Control>("%MatchLoading").Show();
        GetNode<Label>("%LoadingStatus").Text = "Не удалось загрузить арену.";
        GD.PushError($"Не удалось запустить арену: {exception}");
        _network.FailMatch();
    }

    private void OnWorldCellHovered(Vector2I hoveredCell, bool isWithinMap)
    {
        if (!CanAct) return;

        if (_inputMode == InputMode.CastingSpell)
        {
            World.HoverSpellTarget(isWithinMap && _spellTargets.Contains(hoveredCell) ? hoveredCell : null);
            return;
        }

        if (_inputMode != InputMode.SelectingDestination)
            return;

        if (isWithinMap)
            UpdatePathPreview(hoveredCell);
        else
            World.ClearPathPreview();
    }

    private void OnWorldCellClicked(Vector2I clickedCell, MouseButton button)
    {
        if (!CanAct || CurrentMap == null)
            return;

        GD.Print($"Клик по клетке: X = {clickedCell.X}, Y = {clickedCell.Y}");

        if (button == MouseButton.Left)
        {
            HandleLeftMouseClick(clickedCell);
        }
        else if (button == MouseButton.Right)
            HandleRightMouseClick(clickedCell);
    }

    public override void _Input(InputEvent @event)
    {
        if (_castModal?.Visible == true || _worldViewportContainer == null ||
            !_worldViewportContainer.GetGlobalRect().HasPoint(GetGlobalMousePosition()))
            return;

        if (@event is InputEventMouseButton { Pressed: true } button &&
            button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            _arenaCamera.ZoomBy(button.ButtonIndex == MouseButton.WheelUp ? 1.1f : 1f / 1.1f);

        if (!IsMyTurn && @event is InputEventMouseMotion motion &&
            motion.ButtonMask.HasFlag(MouseButtonMask.Middle))
            _arenaCamera.Pan(motion.Relative);
    }

    private void HandleLeftMouseClick(Vector2I clickedCell)
    {
        switch (_inputMode)
        {
            case InputMode.Default:
                if (clickedCell == _localWizard.CurPosition)
                    OnMovementRequested();
                break;

            case InputMode.SelectingDestination:
                bool reachable = _movement.Cells.ContainsKey(clickedCell);
                ChangeInputMode(InputMode.Default);
                if (reachable) RequestMove(clickedCell);
                break;

            case InputMode.CastingSpell:
                if (!_spellTargets.Contains(clickedCell))
                {
                    _leftPanel.SetCastStatus("Выберите подсвеченную клетку.");
                    break;
                }

                World.HoverSpellTarget(clickedCell);
                RequestChallenge(clickedCell);
                break;
        }
    }

    private void RefreshActions() => _leftPanel.SetActionsEnabled(CanMove, CanCast, CanAct);

    private void RequestEndTurn()
    {
        if (!CanAct) return;
        ChangeInputMode(InputMode.Default);
        if (_isOffline)
        {
            OnEndTurnRequested(_localPlayerId, _snapshot.Turn.Round);
            return;
        }

        if (_network.RequestEndTurn(_snapshot.Turn.Round) != Error.Ok)
        {
            _leftPanel.SetCastStatus("Не удалось отправить запрос на завершение хода.");
            return;
        }

        _actionPending = true;
        RefreshActions();
    }

    private void OnEndTurnRequested(int playerId, int round)
    {
        if (!_session.IsHost || _controller == null) return;

        bool accepted = _controller.TryEndTurn(playerId, round);
        if (accepted) PublishState();
        if (!_isOffline) _network.SendEndTurnResult(playerId, accepted);
    }

    private void OnEndTurnResolved(bool accepted)
    {
        _actionPending = false;
        if (IsSpectator) return;
        RefreshActions();
        if (!accepted) _leftPanel.SetCastStatus("Этот ход уже завершён.");
    }

    private void RequestMove(Vector2I target)
    {
        if (_isOffline)
        {
            OnMoveRequested(_localPlayerId, _snapshot.Turn.Round, target);
            return;
        }

        if (_network.RequestMove(_snapshot.Turn.Round, target) != Error.Ok)
        {
            _leftPanel.SetCastStatus("Не удалось отправить запрос на перемещение.");
            return;
        }

        _actionPending = true;
        RefreshActions();
    }

    private void OnMoveRequested(int playerId, int round, Vector2I target)
    {
        if (!_session.IsHost || _controller == null) return;

        bool collected = false;
        bool accepted = round == _controller.Turns.Round && _controller.TryMove(playerId, target, out collected);
        if (accepted) PublishState();
        if (_isOffline) return;

        if (collected)
            _network.SendInventory(playerId, _controller.InventoryFor(playerId));
        _network.SendMoveResult(playerId, accepted);
    }

    private void OnMoveResolved(bool accepted)
    {
        _actionPending = false;
        if (IsSpectator) return;
        RefreshActions();
        if (!accepted)
            _leftPanel.SetCastStatus("Перемещение невозможно. Выберите другую клетку.");
    }

    private void OnMovementRequested()
    {
        if (!CanMove) return;
        _leftPanel.SetCastStatus(string.Empty);
        ChangeInputMode(InputMode.SelectingDestination);
        PreviewMovement();
    }

    private void PreviewMovement()
    {
        var occupied = _snapshot.LivingWizards.Select(wizard => wizard.CurPosition).ToHashSet();
        _movement = new MovementRange(CurrentMap, _localWizard.CurPosition, _snapshot.Settings.PlayerSpeed, occupied.Contains);
        World.ShowHighlight(_movement.Cells);
    }

    private void OnOptionSelected(string word, SpellOption option)
    {
        if (!CanCast) return;

        ChangeInputMode(InputMode.SpellPreview);
        _pendingWord = word;
        _pendingOption = option;
        PreviewSpell();
    }

    private void PreviewSpell()
    {
        var occupied = _snapshot.LivingWizards.Select(wizard => wizard.CurPosition).ToHashSet();
        var spell = Registry.Get(_pendingOption.SpellId);
        _spellTargets = spell.GetTargets(CurrentMap, _localWizard.CurPosition, occupied);
        World.ShowSpellTargets(_spellTargets);
        bool selecting = _inputMode == InputMode.CastingSpell;
        _leftPanel.SetSpellEnabled(!selecting && _spellTargets.Count > 0);
        _leftPanel.SetCastStatus(_spellTargets.Count == 0 ? "Нет доступных целей." :
            selecting ? "Выберите клетку для заклинания." : string.Empty);
    }

    private void OnSpellRequested()
    {
        if (!CanCast || _inputMode != InputMode.SpellPreview || _spellTargets.Count == 0) return;

        ChangeInputMode(InputMode.CastingSpell);
        _leftPanel.SetSpellEnabled(false);
        _leftPanel.SetCastStatus("Выберите клетку для заклинания.");
    }

    private void UpdatePathPreview(Vector2I targetCell)
    {
        World.ShowPathPreview(_movement.GetPathTo(targetCell), _localWizard.CurPosition);
    }

    private void ChangeInputMode(InputMode nextMode)
    {
        if (_inputMode == InputMode.SelectingDestination)
        {
            World.ClearSelectionHighlights();
            _movement = null;
        }

        if (_inputMode is InputMode.SpellPreview or InputMode.CastingSpell &&
            nextMode is not (InputMode.SpellPreview or InputMode.CastingSpell))
        {
            World.ClearSelectionHighlights();
            _leftPanel.ClearSelection();
            _castModal.Hide();
            _spellTargets = null;
            _pendingOption = null;
            _pendingWord = null;
            _leftPanel?.SetCastStatus(string.Empty);
        }

        _inputMode = nextMode;
    }

    private void HandleRightMouseClick(Vector2I clickedCell)
    {
        VirtualCell cellData = CurrentMap.Cells[clickedCell.X, clickedCell.Y];
        ChangeInputMode(InputMode.Default);
        GD.Print($"Клетка {cellData.GetType().Name}");
    }

    private void RenderState(MatchSnapshot snapshot)
    {
        bool wasSpectator = IsSpectator;
        bool firstSnapshot = _snapshot == null;
        bool turnChanged = _snapshot?.Turn.Round != snapshot.Turn.Round ||
            _snapshot?.Turn.ActivePlayerId != snapshot.Turn.ActivePlayerId;
        bool wasWriting = _snapshot?.Turn.WriteSecondsLeft != null;
        _snapshot = snapshot;
        _sinceSnapshot.Restart();
        var local = snapshot.Wizards.SingleOrDefault(w => w.PlayerId == _localPlayerId);
        _localWizard = local is { IsAlive: true } ? local : null;
        _leftPanel.SetTurn(snapshot, _localPlayerId);

        foreach (var id in _wizardViews.Keys.Except(snapshot.LivingWizards.Select(w => w.PlayerId)).ToArray())
        {
            _wizardViews[id].QueueFree();
            _wizardViews.Remove(id);
        }

        var wizards = World.GetNode<Node2D>("Wizards");
        foreach (var wizard in snapshot.LivingWizards)
        {
            if (!_wizardViews.TryGetValue(wizard.PlayerId, out var view))
            {
                view = WizardScene.Instantiate<Wizard>();
                view.Name = $"Wizard_{wizard.PlayerId}";
                wizards.AddChild(view);
                _wizardViews.Add(wizard.PlayerId, view);
            }
            view.Render(wizard, World.Ground, !_isOffline);
        }

        if (IsSpectator)
        {
            if (firstSnapshot || !wasSpectator)
            {
                ChangeInputMode(InputMode.Default);
                _actionPending = false;
                _displayedWords = [];
                _arenaCamera.ShowOverview(World.Ground, new Vector2I(CurrentMap.Width, CurrentMap.Height));
            }
            _leftPanel.ShowPlayers(snapshot.Wizards, local is { IsAlive: false });
        }
        else
        {
            if (!firstSnapshot && wasSpectator)
                _leftPanel.ShowPlayerControls();
            if (turnChanged || (wasWriting && snapshot.Turn.WriteSecondsLeft == null))
            {
                ChangeInputMode(InputMode.Default);
                _leftPanel.ClearSelection();
                _leftPanel.SetCastStatus(string.Empty);
            }
            if (!wasWriting && IsMyTurn && snapshot.Turn.WriteSecondsLeft != null && _pendingOption != null)
            {
                _actionPending = false;
                _castModal.ShowModal(_pendingWord, _pendingOption);
            }
            if (firstSnapshot || wasSpectator || IsMyTurn)
                _arenaCamera.FocusPlayer(_wizardViews[_localPlayerId].GlobalPosition);
            RenderPlayerHud();
            if (CanAct)
            {
                if (_inputMode == InputMode.SelectingDestination)
                    PreviewMovement();
                else if (_inputMode is InputMode.SpellPreview or InputMode.CastingSpell)
                    PreviewSpell();
            }
        }

        UpdateClock();
        var words = snapshot.Pickups.ToDictionary(item => item.Cell, item => item.Word);
        foreach (var cell in _pickups.Keys.Except(words.Keys).ToArray())
        {
            _pickups[cell].QueueFree();
            _pickups.Remove(cell);
        }

        var parent = World.GetNode<Node2D>("Pickups");
        foreach (var (cell, word) in words)
        {
            if (_pickups.ContainsKey(cell)) continue;
            var pickup = new WordPickup();
            parent.AddChild(pickup);
            pickup.Setup(word, cell, World.Ground);
            _pickups.Add(cell, pickup);
        }
    }

    private void RenderPlayerHud()
    {
        _leftPanel.SetHealth(_localWizard.Health, _localWizard.MaxHealth);
        RefreshActions();
        if (_isOffline)
            RenderInventory(_controller.InventoryFor(_localPlayerId).ToArray());
    }

    private void RenderInventory(InventoryWordData[] inventory)
    {
        if (!IsSpectator && !_displayedWords.SequenceEqual(inventory))
        {
            _leftPanel.SetWords(inventory, Registry);
            _displayedWords = inventory;
            RefreshActions();
        }
    }

    private void RequestChallenge(Vector2I target)
    {
        _actionPending = true;
        RefreshActions();
        if (_isOffline)
            OnChallengeRequested(_localPlayerId, _snapshot.Turn.Round, _pendingOption.ChallengeId, target);
        else if (_network.RequestChallenge(_snapshot.Turn.Round, _pendingOption.ChallengeId, target) != Error.Ok)
        {
            OnCastResolved(CastOutcome.Rejected);
            _leftPanel.SetCastStatus("Не удалось отправить запрос на заклинание.");
        }
    }

    private void OnChallengeRequested(int playerId, int round, string challengeId, Vector2I target)
    {
        if (!_session.IsHost || _controller == null) return;

        if (_controller.TryStartChallenge(playerId, round, challengeId, target))
            PublishState();
        else if (_isOffline)
            OnCastResolved(CastOutcome.Rejected);
        else
            _network.SendCastResult(playerId, CastOutcome.Rejected);
    }

    private void SendAnswer(string challengeId, string sentence, bool submit)
    {
        if (!_castModal.Visible || _pendingOption?.ChallengeId != challengeId || _actionPending) return;

        if (_isOffline)
        {
            OnAnswerReceived(_localPlayerId, challengeId, sentence, submit);
            return;
        }

        if (_network.SendAnswer(challengeId, sentence, submit) != Error.Ok)
        {
            _leftPanel.SetCastStatus("Не удалось отправить ответ хосту.");
            return;
        }

        if (submit)
        {
            _actionPending = true;
            _castModal.Hide();
            _leftPanel.SetCastStatus("Проверяем ответ…");
        }
    }

    private void OnAnswerReceived(int playerId, string challengeId, string sentence, bool submit)
    {
        if (!_session.IsHost || _controller == null) return;
        if (_controller.Turns.TryUpdateAnswer(playerId, challengeId, sentence) && submit)
            ResolveChallenge();
    }

    private void ResolveChallenge()
    {
        if (_controller.Turns.ActivePlayerId is not int playerId) return;
        var resolved = _controller.ResolveChallenge();
        PublishState();
        if (_snapshot.Result != null || resolved is not { } result) return;
        if (_isOffline)
        {
            OnCastResolved(result.Outcome);
            return;
        }

        if (result.Outcome is CastOutcome.Applied or CastOutcome.Miscast)
            _network.SendInventory(playerId, _controller.InventoryFor(playerId));
        _network.SendCastResult(playerId, result.Outcome);
    }

    private void OnCastResolved(CastOutcome outcome)
    {
        _actionPending = false;
        if (IsSpectator) return;
        ChangeInputMode(InputMode.Default);
        RefreshActions();
        _leftPanel.SetCastStatus(outcome switch
        {
            CastOutcome.Applied => "Заклинание применено.",
            CastOutcome.Miscast => "Ответ неверный. Сработало наказание.",
            CastOutcome.Rejected => "Заклинание нельзя применить к этой цели.",
            CastOutcome.TargetLost => "Цель выбыла. Слово сохранено, можно выбрать другую цель.",
            _ => "Не удалось применить заклинание. Проверьте настройки урока."
        });
    }
}
