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
    private bool _spectating;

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
    private bool _movePending;
    private SubViewportContainer _worldViewportContainer;
    private ArenaCamera _arenaCamera;
    private MatchLeftPanel _leftPanel;
    private ModalLayer _castModal;
    private string _pendingWord;
    private SpellOption _pendingOption;
    private Dictionary<Vector2I, int> _spellTargets;
    private Vector2I? _pendingTargetCell;
    private int _castDurationSeconds;
    private InventoryWordData[] _displayedWords = [];
    private readonly Dictionary<Vector2I, WordPickup> _pickups = new();

    public override void _Ready()
    {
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
            if (!_castModal.Visible && _inputMode is InputMode.SpellPreview or InputMode.CastingSpell)
                ChangeInputMode(InputMode.Default);
        };
        _leftPanel.SpellRequested += OnSpellRequested;
        _castModal.Submitted += OnAnswerSubmitted;

        GetNode<Button>("%LeaveMatch").Pressed += _network.LeaveMatch;
        if (!_network.IsLoading)
        {
            StartArena();
            return;
        }

        GetNode<Control>("%ScreenLayout").Hide();
        GetNode<Control>("%MatchLoading").Show();
        _network.AllScenesReady += StartArena;
        _network.SnapshotReceived += ApplySnapshot;
        _network.MoveRequested += OnMoveRequested;
        _network.MoveResolved += OnMoveResolved;
        _network.InventoryReceived += RenderInventory;
        _network.SceneReady();
    }

    public override void _ExitTree()
    {
        _network.AllScenesReady -= StartArena;
        _network.SnapshotReceived -= ApplySnapshot;
        _network.MoveRequested -= OnMoveRequested;
        _network.MoveResolved -= OnMoveResolved;
        _network.InventoryReceived -= RenderInventory;
    }

    private void StartArena()
    {
        var session = GetNode<GameSession>("/root/GameSession");
        if (!session.IsHost)
        {
            _localPlayerId = Multiplayer.GetUniqueId();
            Registry.Build();
            GetNode<Label>("%LoadingStatus").Text = "Ожидаем карту от хоста…";
            return;
        }

        try
        {
            _spectating = session.Players.Count > 0;
            var players = _spectating
                ? session.Players
                : new Dictionary<int, string> { [_localPlayerId] = "Игрок" };
            _controller = new MatchController(MatchController.LoadArena(ArenaPaths, ArenaIndex),
                players, session.MatchSettings ?? session.Settings, Registry, session.Lesson);
            PublishState();
        }
        catch (Exception exception)
        {
            ShowLoadError(exception);
        }
    }

    private void PublishState()
    {
        var snapshot = _controller.CreateSnapshot();
        ApplySnapshot(snapshot);
        if (_spectating) _network.SendSnapshot(snapshot);
    }

    private void ApplySnapshot(MatchSnapshot snapshot)
    {
        try
        {
            if (CurrentMap == null)
            {
                // Путь к файлу выбираем только из локального списка арен.
                var loader = new MapLoader();
                CurrentMap = _controller?.Map ?? ArenaPaths.Select(loader.Load)
                    .FirstOrDefault(map => map.Id == snapshot.ArenaId)
                    ?? throw new InvalidOperationException($"Нет арены {snapshot.ArenaId}.");

                GetNode<GameSession>("/root/GameSession").ApplyMatchSettings(snapshot.Settings);
                _castDurationSeconds = snapshot.Settings.TimeToWrite;
                World.Render(CurrentMap);
                if (_spectating)
                    _arenaCamera.ShowOverview(World.Ground, new Vector2I(CurrentMap.Width, CurrentMap.Height));
            }

            RenderState(snapshot);
            GetNode<Control>("%MatchLoading").Hide();
            GetNode<Control>("%ScreenLayout").Show();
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
    }

    private void OnWorldCellHovered(Vector2I hoveredCell, bool isWithinMap)
    {
        if (_castModal?.Visible == true) return;

        if (_inputMode == InputMode.CastingSpell)
        {
            World.HoverSpellTarget(isWithinMap && _spellTargets.ContainsKey(hoveredCell) ? hoveredCell : null);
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
        if (_movePending || _spectating || CurrentMap == null || _castModal?.Visible == true)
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

        if (_spectating && @event is InputEventMouseMotion motion &&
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
                if (!_spellTargets.ContainsKey(clickedCell))
                {
                    _leftPanel.SetCastStatus("Выберите подсвеченную клетку.");
                    break;
                }

                World.HoverSpellTarget(clickedCell);
                _pendingTargetCell = clickedCell;
                _castModal.ShowModal(_pendingWord, _pendingOption, _castDurationSeconds);
                break;
        }
    }

    private void RequestMove(Vector2I target)
    {
        if (_controller != null)
        {
            OnMoveRequested(_localPlayerId, target);
            return;
        }

        if (_network.RequestMove(target) != Error.Ok)
        {
            _leftPanel.SetCastStatus("Не удалось отправить запрос на перемещение.");
            return;
        }

        _movePending = true;
        _leftPanel.SetMovementEnabled(false);
    }

    private void OnMoveRequested(int playerId, Vector2I target)
    {
        if (_controller == null) return;

        bool accepted = _controller.TryMove(playerId, target, out bool collected);
        if (accepted) PublishState();
        if (!_spectating) return;

        if (collected)
            _network.SendInventory(playerId, _controller.InventoryFor(playerId));
        _network.SendMoveResult(playerId, accepted);
    }

    private void OnMoveResolved(bool accepted)
    {
        _movePending = false;
        _leftPanel.SetMovementEnabled(_localWizard.Health > 0);
        if (!accepted)
            _leftPanel.SetCastStatus("Перемещение невозможно. Выберите другую клетку.");
    }

    private void OnMovementRequested()
    {
        if (_movePending || _spectating || _castModal.Visible || _localWizard.Health == 0) return;
        _leftPanel.SetCastStatus(string.Empty);
        ChangeInputMode(InputMode.SelectingDestination);
        PreviewMovement();
    }

    private void PreviewMovement()
    {
        var occupied = _snapshot.Wizards.Select(wizard => wizard.CurPosition).ToHashSet();
        _movement = new MovementRange(CurrentMap, _localWizard.CurPosition, _snapshot.Settings.PlayerSpeed, occupied.Contains);
        World.ShowHighlight(_movement.Cells);
    }

    private void OnOptionSelected(string word, SpellOption option)
    {
        if (_controller == null || _spectating || _castModal.Visible || _localWizard.Health == 0) return;

        ChangeInputMode(InputMode.SpellPreview);
        _pendingWord = word;
        _pendingOption = option;
        _spellTargets = _controller.GetSpellTargets(_localPlayerId, option.SpellId);
        World.ShowSpellTargets(_spellTargets.Keys);
        _leftPanel.SetSpellEnabled(_spellTargets.Count > 0);
        _leftPanel.SetCastStatus(_spellTargets.Count == 0 ? "Нет доступных целей." : string.Empty);
    }

    private void OnSpellRequested()
    {
        if (_inputMode != InputMode.SpellPreview || _spellTargets.Count == 0) return;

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
            _castModal.HideModal();
            _spellTargets = null;
            _pendingOption = null;
            _pendingWord = null;
            _pendingTargetCell = null;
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
        _snapshot = snapshot;
        var wizards = World.GetNode<Node2D>("Wizards");
        foreach (var wizard in snapshot.Wizards)
        {
            if (!_wizardViews.TryGetValue(wizard.PlayerId, out var view))
            {
                view = WizardScene.Instantiate<Wizard>();
                view.Name = $"Wizard_{wizard.PlayerId}";
                wizards.AddChild(view);
                _wizardViews.Add(wizard.PlayerId, view);
            }
            view.Render(wizard, World.Ground, _spectating || _controller == null);
        }

        if (_spectating)
            _leftPanel.ShowPlayers(snapshot.Wizards);
        else
        {
            _localWizard = snapshot.Wizards.Single(w => w.PlayerId == _localPlayerId);
            _arenaCamera.GlobalPosition = _wizardViews[_localPlayerId].GlobalPosition;
            RenderPlayerHud();
            if (_inputMode == InputMode.SelectingDestination)
                PreviewMovement();
        }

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
        _leftPanel.SetMovementEnabled(!_movePending && _localWizard.Health > 0);
        if (_controller != null)
            RenderInventory(_controller.InventoryFor(_localPlayerId).ToArray());
    }

    private void RenderInventory(InventoryWordData[] inventory)
    {
        if (!_displayedWords.SequenceEqual(inventory))
        {
            _leftPanel.SetWords(inventory, Registry, canCast: _controller != null);
            _displayedWords = inventory;
        }
    }

    private void OnAnswerSubmitted(string challengeId, string sentence)
    {
        if (_inputMode != InputMode.CastingSpell || _pendingTargetCell is not { } target ||
            _pendingOption?.ChallengeId != challengeId)
            return;

        var result = _controller.SubmitCast(_localPlayerId, new CastRequest(challengeId, sentence, target));
        ChangeInputMode(InputMode.Default);
        PublishState();
        _leftPanel.SetCastStatus(result.Outcome switch
        {
            CastOutcome.Applied => "Заклинание применено.",
            CastOutcome.Miscast => "Ответ неверный. Сработало наказание.",
            CastOutcome.Rejected => "Заклинание нельзя применить к этой цели.",
            _ => "Не удалось применить заклинание. Проверьте настройки урока."
        });
    }
}
