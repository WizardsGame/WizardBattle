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
    private const int LocalPlayerId = 1;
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

    public MapData CurrentMap => _controller?.Map;

    [Export] public SpellRegistry Registry { get; set; }

    [Export] public PackedScene WizardScene { get; set; }

    private MatchNetwork _network;
    private MatchController _controller;
    private readonly Dictionary<int, Wizard> _wizardViews = new();
    private WizardState LocalWizard => _controller.Wizards[LocalPlayerId];
    private MovementRange _movement;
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
        if (!_network.IsLoading)
        {
            StartArena();
            return;
        }

        GetNode<Control>("%ScreenLayout").Hide();
        GetNode<Control>("%MatchLoading").Show();
        GetNode<Button>("%LeaveMatch").Pressed += _network.LeaveMatch;
        _network.AllScenesReady += OnAllScenesReady;
        _network.SceneReady();
    }

    public override void _ExitTree()
    {
        _network.AllScenesReady -= OnAllScenesReady;
    }

    private void OnAllScenesReady()
    {
        // До получения снимка клиент не генерирует свою арену и не создаёт локального мага.
        if (!GetNode<GameSession>("/root/GameSession").IsHost)
        {
            GetNode<Label>("%LoadingStatus").Text = "Все игроки готовы. Ожидаем карту от хоста…";
            return;
        }

        StartArena();
    }

    private void StartArena()
    {
        try
        {
            _worldViewportContainer = GetNode<SubViewportContainer>("%WorldViewportContainer");
            _arenaCamera = GetNode<ArenaCamera>("%ArenaCamera");
            World.CellClicked += OnWorldCellClicked;
            World.CellHovered += OnWorldCellHovered;
            _worldViewportContainer.MouseExited += () => OnWorldCellHovered(default, false);

            var session = GetNode<GameSession>("/root/GameSession");
            var settings = session.MatchSettings ?? session.Settings;
            _castDurationSeconds = settings.TimeToWrite;
            _spectating = session.IsHost && session.Players.Count > 0;
            var players = _spectating
                ? session.Players
                : new Dictionary<int, string> { [LocalPlayerId] = "Игрок" };
            _controller = new MatchController(MatchController.LoadArena(ArenaPaths, ArenaIndex),
                players, settings.PlayerSpeed, Registry, session.IsHost ? session.Lesson : null);
            World.Render(CurrentMap);

            var wizards = World.GetNode<Node2D>("Wizards");
            foreach (int id in _controller.Wizards.Keys)
            {
                var view = WizardScene.Instantiate<Wizard>();
                view.Name = $"Wizard_{id}";
                wizards.AddChild(view);
                _wizardViews.Add(id, view);
            }
            if (_spectating)
                _arenaCamera.ShowOverview(World.Ground, new Vector2I(CurrentMap.Width, CurrentMap.Height));

            _leftPanel = GetNode<MatchLeftPanel>("%LeftPanel");
            _leftPanel.MovementRequested += OnMovementRequested;
            _leftPanel.OptionSelected += OnOptionSelected;
            _leftPanel.SelectionCleared += () =>
            {
                if (!_castModal.Visible && _inputMode is InputMode.SpellPreview or InputMode.CastingSpell)
                    ChangeInputMode(InputMode.Default);
            };
            _leftPanel.SpellRequested += OnSpellRequested;

            _castModal = GetNode<ModalLayer>("HUD/ModalLayer");
            _castModal.Submitted += OnAnswerSubmitted;

            RenderState();
            GetNode<Control>("%MatchLoading").Hide();
            GetNode<Control>("%ScreenLayout").Show();
        }
        catch (Exception exception)
        {
            GetNode<Label>("%LoadingStatus").Text = "Не удалось загрузить арену.";
            GD.PushError($"Не удалось запустить арену: {exception}");
        }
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
        if (_spectating || CurrentMap == null || _castModal?.Visible == true)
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
                if (clickedCell == LocalWizard.CurPosition)
                    OnMovementRequested();
                break;

            case InputMode.SelectingDestination:
                if (_controller.TryMove(LocalPlayerId, clickedCell))
                    RenderState();
                ChangeInputMode(InputMode.Default);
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

    private void OnMovementRequested()
    {
        if (_spectating || _castModal.Visible || LocalWizard.Health == 0) return;
        _leftPanel.SetCastStatus(string.Empty);
        ChangeInputMode(InputMode.SelectingDestination);
        _movement = _controller.GetMovementRange(LocalPlayerId);
        World.ShowHighlight(_movement.Cells);
    }

    private void OnOptionSelected(string word, SpellOption option)
    {
        if (_spectating || _castModal.Visible || LocalWizard.Health == 0) return;

        ChangeInputMode(InputMode.SpellPreview);
        _pendingWord = word;
        _pendingOption = option;
        _spellTargets = _controller.GetSpellTargets(LocalPlayerId, option.SpellId);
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
        World.ShowPathPreview(_movement.GetPathTo(targetCell), LocalWizard.CurPosition);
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

    private void RenderState()
    {
        foreach (var (id, wizard) in _controller.Wizards)
            _wizardViews[id].Render(wizard, World.Ground, _wizardViews.Count > 1 || _spectating);

        if (_spectating)
            _leftPanel.ShowPlayers(_controller.Wizards.Values);
        else
        {
            _arenaCamera.GlobalPosition = _wizardViews[LocalPlayerId].GlobalPosition;
            RenderPlayerHud();
        }

        foreach (var cell in _pickups.Keys.Except(_controller.Pickups.Keys).ToArray())
        {
            _pickups[cell].QueueFree();
            _pickups.Remove(cell);
        }

        var parent = World.GetNode<Node2D>("Pickups");
        foreach (var (cell, word) in _controller.Pickups)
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
        _leftPanel.SetHealth(LocalWizard.Health, LocalWizard.MaxHealth);
        var inventory = _controller.InventoryFor(LocalPlayerId).ToArray();
        if (!_displayedWords.SequenceEqual(inventory))
        {
            _leftPanel.SetWords(inventory, Registry);
            _displayedWords = inventory;
        }
    }

    private void OnAnswerSubmitted(string challengeId, string sentence)
    {
        if (_inputMode != InputMode.CastingSpell || _pendingTargetCell is not { } target ||
            _pendingOption?.ChallengeId != challengeId)
            return;

        var result = _controller.SubmitCast(LocalPlayerId, new CastRequest(challengeId, sentence, target));
        ChangeInputMode(InputMode.Default);
        RenderState();
        _leftPanel.SetCastStatus(result.Outcome switch
        {
            CastOutcome.Applied => "Заклинание применено.",
            CastOutcome.Miscast => "Ответ неверный. Сработало наказание.",
            CastOutcome.Rejected => "Заклинание нельзя применить к этой цели.",
            _ => "Не удалось применить заклинание. Проверьте настройки урока."
        });
    }
}
