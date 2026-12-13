using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WizardBattle.Lessons;
using WizardBattle.Maps;
using WizardBattle.Player;
using WizardBattle.Session;

namespace WizardBattle.Game;

public enum InputMode
{
    Default, // Ожидание выбора
    WizardPlayerSelected, // Игрок выбрал себя, ждём клетку куда переместиться
    SpellPreview, // Показываем доступные цели до нажатия «Заклинание»
    CastingSpell // Ждём цель заклинания
}

public partial class Match : Node2D
{
    // TODO: заменить тестовое количество экземпляров правилами спавна слов.
    private const int PickupCopiesPerWord = 5;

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

    //------пока я спавню только одного мага, прямо в match--------
    //TODO: надо будет сделать отдельный спавнер
    [Export] public SpellRegistry Registry { get; set; }

    private WizardPlayer _wizardPlayer; // сам игрок (singleton)
    private List<Wizard> _wizards = new(); // другие игроки
    private WizardPlayer _selectedWizard;
    private SubViewportContainer _worldViewportContainer;
    private SubViewport _worldViewport;
    private Camera2D _arenaCamera;
    private Vector2 _lastArenaViewportSize = Vector2.Zero;
    private MatchLeftPanel _leftPanel;
    private ModalLayer _castModal;
    private CastResolver _castResolver;
    private string _pendingWord;
    private SpellOption _pendingOption;
    private Dictionary<Vector2I, int> _spellTargets;
    private Vector2I? _pendingTargetCell;
    private int _castDurationSeconds;
    private readonly Dictionary<Vector2I, WordPickup> _pickups = new();

    //-------------------------------------------------------------
    public override void _Ready()
    {
        try
        {
            _worldViewportContainer = GetNode<SubViewportContainer>("%WorldViewportContainer");
            _worldViewport = GetNode<SubViewport>("%WorldViewport");
            _arenaCamera = GetNode<Camera2D>("%ArenaCamera");
            World.CellClicked += OnWorldCellClicked;
            World.CellHovered += OnWorldCellHovered;
            _worldViewportContainer.MouseExited += () => OnWorldCellHovered(default, false);

            if (ArenaPaths is null || ArenaPaths.Length == 0)
                throw new InvalidOperationException("Список ArenaPaths пуст.");

            if (ArenaIndex < -1 || ArenaIndex >= ArenaPaths.Length)
                throw new InvalidOperationException("ArenaIndex должен быть -1 или индексом из ArenaPaths.");

            int index = ArenaIndex == -1 ? GD.RandRange(0, ArenaPaths.Length - 1) : ArenaIndex;
            CurrentMap = new MapLoader().Load(ArenaPaths[index]);
            World.Render(CurrentMap);

            GD.Print($"Арена: {CurrentMap.Id} ({CurrentMap.Width} x {CurrentMap.Height}), индекс {index}.");

            LoadWizards();

            _leftPanel = GetNode<MatchLeftPanel>("%LeftPanel");
            _leftPanel.MovementRequested += OnMovementRequested;
            _leftPanel.OptionSelected += OnOptionSelected;
            _leftPanel.SelectionCleared += () =>
            {
                if (!_castModal.Visible && _inputMode is InputMode.SpellPreview or InputMode.CastingSpell)
                    ChangeInputMode(InputMode.Default);
            };
            _leftPanel.SpellRequested += OnSpellRequested;
            UpdateHealth();

            _castModal = GetNode<ModalLayer>("HUD/ModalLayer");
            _castModal.Submitted += OnAnswerSubmitted;

            var session = GetNode<GameSession>("/root/GameSession");
            _castDurationSeconds = session.MatchSettings?.TimeToWrite ?? session.Settings.TimeToWrite;
            Registry?.Build();
            if (session.IsHost && session.Lesson is { } lesson && Registry != null && _wizardPlayer != null)
            {
                _castResolver = new CastResolver(lesson, Registry);
                SpawnPickups(lesson);
            }
        }
        catch (Exception exception)
        {
            GD.PushError($"Не удалось запустить арену: {exception}");
        }
    }

    public override void _Process(double delta)
    {
        if (_worldViewport == null || _arenaCamera == null || CurrentMap == null)
            return;

        Vector2 viewportSize = _worldViewport.Size;
        if (viewportSize == _lastArenaViewportSize || viewportSize == Vector2.Zero)
            return;

        _lastArenaViewportSize = viewportSize;
        FitArenaCamera(viewportSize);
    }

    private void FitArenaCamera(Vector2 viewportSize)
    {
        Vector2I tileSize = World.Ground.TileSet.TileSize;
        Vector2 mapSize = new(CurrentMap.Width * tileSize.X, CurrentMap.Height * tileSize.Y);
        Vector2 mapCenter = new(mapSize.X / 2f, mapSize.Y / 2f);

        _arenaCamera.Position = World.ToLocal(World.Ground.ToGlobal(mapCenter));

        float fitZoom = Mathf.Min(viewportSize.X / mapSize.X, viewportSize.Y / mapSize.Y) * 0.9f;
        _arenaCamera.Zoom = Vector2.One * fitZoom;
    }

    private void OnWorldCellHovered(Vector2I hoveredCell, bool isWithinMap)
    {
        if (_castModal?.Visible == true) return;

        if (_inputMode == InputMode.CastingSpell)
        {
            World.HoverSpellTarget(isWithinMap && _spellTargets.ContainsKey(hoveredCell) ? hoveredCell : null);
            return;
        }

        if (_inputMode != InputMode.WizardPlayerSelected)
            return;

        if (isWithinMap)
            UpdatePathPreview(hoveredCell);
        else
            World.ClearPathPreview();
    }

    private void OnWorldCellClicked(Vector2I clickedCell, MouseButton button)
    {
        if (CurrentMap == null || _castModal?.Visible == true)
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
        if (_castModal?.Visible == true || @event is not InputEventMouseButton mouseButton || !mouseButton.Pressed ||
            mouseButton.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown) ||
            _worldViewportContainer == null ||
            !_worldViewportContainer.GetGlobalRect().HasPoint(GetGlobalMousePosition()))
        {
            return;
        }

        var playerCamera = _wizardPlayer?.GetNodeOrNull<Camera2D>("%PlayerCamera");
        if (playerCamera == null)
            return;

        float zoomFactor = mouseButton.ButtonIndex == MouseButton.WheelUp ? 1.1f : 1f / 1.1f;
        float zoom = Mathf.Clamp(playerCamera.Zoom.X * zoomFactor, 0.5f, 4f);
        playerCamera.Zoom = new Vector2(zoom, zoom);
    }

    private void HandleLeftMouseClick(Vector2I clickedCell)
    {
        switch (_inputMode)
        {
            case InputMode.Default:
                //Wizard clickedWizard = _wizards.Find(w => w.curPosition == clickedCell);
                if (_wizardPlayer == null || clickedCell != _wizardPlayer.CurPosition) break;
                BeginWizardSelection(_wizardPlayer);
                break;

            case InputMode.WizardPlayerSelected:
                if (_selectedWizard == null || clickedCell == _selectedWizard.CurPosition ||
                    !_wizardPlayer.IsCellReachable(clickedCell) ||
                    _wizards.Exists(w => w.CurPosition == clickedCell))
                {
                    GD.Print("Выделение снято");
                    ChangeInputMode(InputMode.Default);
                    break;
                }

                // Используем тот же расчёт достижимости, который был сделан при выборе мага.
                // GetPathTo восстанавливает путь из этого кэша, не запуская новый поиск.
                List<Vector2I> path = _wizardPlayer.GetPathTo(clickedCell);
                _selectedWizard.PlaceOnCell(clickedCell, World.Ground);
                TryCollectPickupAt(clickedCell);
                GD.Print($"Построен путь длиной в {path.Count} шагов. Конечная цель: {clickedCell}");
                foreach (var pos in path)
                {
                    GD.Print($"({pos})->");
                }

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
        if (_wizardPlayer == null || _castModal.Visible) return;
        _leftPanel.SetCastStatus(string.Empty);
        BeginWizardSelection(_wizardPlayer);
    }

    private void OnOptionSelected(string word, SpellOption option)
    {
        if (_wizardPlayer == null || _castModal.Visible) return;

        ChangeInputMode(InputMode.SpellPreview);
        _pendingWord = word;
        _pendingOption = option;
        var spell = Registry.Get(option.SpellId);
        _spellTargets = spell.GetTargets(BuildCastContext(_wizardPlayer.CurPosition));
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

    private Wizard FindWizardAt(Vector2I cell) =>
        _wizardPlayer.CurPosition == cell ? _wizardPlayer : _wizards.Find(wizard => wizard.CurPosition == cell);

    private CastContext BuildCastContext(Vector2I targetCell) => new()
    {
        Caster = _wizardPlayer,
        TargetCell = targetCell,
        TargetWizard = FindWizardAt(targetCell),
        Map = CurrentMap,
        Ground = World.Ground,
        FindWizardAt = FindWizardAt
    };

    private void BeginWizardSelection(WizardPlayer wizard)
    {
        _selectedWizard = wizard;
        ChangeInputMode(InputMode.WizardPlayerSelected);

        var reachableCells = wizard.CalculateReachableCells(CurrentMap, _wizards);
        World.ShowHighlight(reachableCells);
        GD.Print($"Выбран игрок {_selectedWizard.CurPosition}");
    }

    private void UpdatePathPreview(Vector2I targetCell)
    {
        if (_wizardPlayer == null || !_wizardPlayer.IsCellReachable(targetCell) ||
            _wizards.Exists(w => w.CurPosition == targetCell))
        {
            World.ClearPathPreview();
            return;
        }

        World.ShowPathPreview(_wizardPlayer.GetPathTo(targetCell), _wizardPlayer.CurPosition);
    }

    private void ChangeInputMode(InputMode nextMode)
    {
        if (_inputMode == InputMode.WizardPlayerSelected)
            World?.ClearSelectionHighlights();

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
        if (nextMode == InputMode.Default)
            _selectedWizard = null;
    }

    private void HandleRightMouseClick(Vector2I clickedCell)
    {
        VirtualCell cellData = CurrentMap.Cells[clickedCell.X, clickedCell.Y];
        ChangeInputMode(InputMode.Default);
        GD.Print($"Клетка {cellData.GetType().Name}");
    }

    //----------------------------Временно--------------------------------------------
    // Сейчас мы собираем всех ЗАРАНЕЕ вручную созданных магов из узла World/Wizards
    // TODO: Сделать спавнер, который будет создавать одного WizardPlayer и много Wizard
    private void LoadWizards()
    {
        if (WizardPlayer.Instance == null)
        {
            GD.PrintErr("На сцене не найден WizardPlayer!");
            return;
        }

        _wizardPlayer = WizardPlayer.Instance;
        _wizardPlayer.PlaceOnCell(new Vector2I(1, 1), World.Ground);

        var wizardsParent = World?.GetNodeOrNull<Node>("Wizards");
        if (wizardsParent != null)
        {
            _wizards.Clear();
            for (int i = 0; i < wizardsParent.GetChildCount(); i++)
            {
                if (wizardsParent.GetChild(i) is Wizard wizard && wizard != _wizardPlayer)
                    _wizards.Add(wizard);
            }
        }
    }

    private void SpawnPickups(SessionLesson lesson)
    {
        var parent = World.GetNode<Node2D>("Pickups");
        var freeCells = new List<Vector2I>();
        for (int y = 0; y < CurrentMap.Height; y++)
        {
            for (int x = 0; x < CurrentMap.Width; x++)
            {
                var cell = new Vector2I(x, y);
                if (CurrentMap.Cells[x, y].IsWalkable && FindWizardAt(cell) == null)
                    freeCells.Add(cell);
            }
        }

        var cells = freeCells.ToArray();
        Random.Shared.Shuffle(cells.AsSpan());
        var words = lesson.SentencesByWord
            .Where(entry => entry.Value.Any(lesson.SpellIdBySentence.ContainsKey))
            .Select(entry => entry.Key)
            .ToArray();

        int index = 0;
        for (int copy = 0; copy < PickupCopiesPerWord; copy++)
        {
            foreach (var word in words)
            {
                if (index == cells.Length)
                {
                    GD.PushWarning("На карте не хватило свободных клеток для всех экземпляров слов.");
                    return;
                }

                var cell = cells[index++];
                var pickup = new WordPickup();
                parent.AddChild(pickup);
                pickup.Setup(word, cell, World.Ground);
                _pickups.Add(cell, pickup);
            }
        }
    }

    private void TryCollectPickupAt(Vector2I cell)
    {
        if (!_pickups.TryGetValue(cell, out var pickup) || !_castResolver.TryCollect(pickup.Word)) return;

        _pickups.Remove(cell);
        pickup.QueueFree();
        _leftPanel.SetWords(_castResolver.Inventory, Registry);
    }

    private void OnAnswerSubmitted(string challengeId, string sentence)
    {
        if (_inputMode != InputMode.CastingSpell || _pendingTargetCell is not { } target ||
            _pendingOption?.ChallengeId != challengeId)
            return;

        var result = _castResolver.Submit(_pendingWord, new CastRequest(challengeId, sentence, target), BuildCastContext(target));
        if (result.Outcome is CastOutcome.Applied or CastOutcome.Miscast)
            _leftPanel.SetWords(_castResolver.Inventory, Registry);
        if (result.Outcome == CastOutcome.Applied)
            TryCollectPickupAt(_wizardPlayer.CurPosition);

        ChangeInputMode(InputMode.Default);
        UpdateHealth();
        _leftPanel.SetCastStatus(result.Outcome switch
        {
            CastOutcome.Applied => "Заклинание применено.",
            CastOutcome.Miscast => "Ответ неверный. Сработало наказание.",
            CastOutcome.Rejected => "Заклинание нельзя применить к этой цели.",
            _ => "Не удалось применить заклинание. Проверьте настройки урока."
        });
    }

    private void UpdateHealth()
    {
        if (_wizardPlayer != null)
            _leftPanel.SetHealth(_wizardPlayer.Health, _wizardPlayer.MaxHealth);
    }
}
