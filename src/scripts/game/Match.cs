using System;
using System.Collections.Generic;
using Godot;
using WizardBattle.Maps;
using WizardBattle.Player;
using WizardBattle.Session;

namespace WizardBattle.Game;

public enum InputMode
{
	Default, // Ожидание выбора
	WizardPlayerSelected, // Игрок выбрал себя, ждём клетку куда переместиться
	CastingSpell // Выбрано заклинание, ждём цель заклинания
}

public partial class Match : Node2D
{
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

            if (ArenaPaths is null || ArenaPaths.Length == 0)
                throw new InvalidOperationException("Список ArenaPaths пуст.");

			if (ArenaIndex < -1 || ArenaIndex >= ArenaPaths.Length)
				throw new InvalidOperationException("ArenaIndex должен быть -1 или индексом из ArenaPaths.");

			int index = ArenaIndex == -1 ? GD.RandRange(0, ArenaPaths.Length - 1) : ArenaIndex;
			CurrentMap = new MapLoader().Load(ArenaPaths[index]);
			World.Render(CurrentMap);

			GD.Print($"Арена: {CurrentMap.Id} ({CurrentMap.Width} x {CurrentMap.Height}), индекс {index}.");

            LoadWizards();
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
        if (_inputMode != InputMode.WizardPlayerSelected)
            return;

        if (isWithinMap)
            UpdatePathPreview(hoveredCell);
        else
            World.ClearPathPreview();
    }

    private void OnWorldCellClicked(Vector2I clickedCell, MouseButton button)
    {
        if (CurrentMap == null)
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
        if (@event is not InputEventMouseButton mouseButton || !mouseButton.Pressed ||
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

	private string _pendingSentence = "";

	public void SetPendingSentence(string sentence)
	{
		_pendingSentence = sentence;
	}

	public void BeginCastingSpell(string sentence)
	{
		if (_wizardPlayer == null) return;
		_pendingSentence = sentence;
		_selectedWizard = _wizardPlayer;
		ChangeInputMode(InputMode.CastingSpell);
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
				GD.Print($"Построен путь длиной в {path.Count} шагов. Конечная цель: {clickedCell}");
				foreach (var pos in path)
				{
					GD.Print($"({pos})->");
				}

				ChangeInputMode(InputMode.Default);
				break;

			case InputMode.CastingSpell:
			{
				if (_selectedWizard == null) break;

				var ctx = new CastContext
				{
					Caster = _selectedWizard,
					TargetCell = clickedCell,
					TargetWizard = clickedCell == _wizardPlayer.CurPosition
					? _wizardPlayer
					: _wizards.Find(w => w.CurPosition == clickedCell),
					Map = CurrentMap,
					Ground = World.Ground,
					WorldRoot = World
				};

				bool ok = _selectedWizard.CastSentence(_pendingSentence, ctx);
				GD.Print(ok ? "Заклинание применено." : "Сработало наказание.");

				ChangeInputMode(InputMode.Default);
				break;
			}
		}
	}

	private void BeginWizardSelection(WizardPlayer wizard)
	{
		_selectedWizard = wizard;
		ChangeInputMode(InputMode.WizardPlayerSelected);

		var reachableCells = wizard.CalculateReachableCells(CurrentMap, _wizards);
		World.ShowHighlight(reachableCells);
		GD.Print($"Выбран игрок {_selectedWizard.CurPosition}");
	}

	// Точка входа для UI/системы заклинаний: после выбора заклинания можно вызвать этот метод.
	public void BeginCastingSpell()
	{
		if (_wizardPlayer == null) return;

		_selectedWizard = _wizardPlayer;
		ChangeInputMode(InputMode.CastingSpell);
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

        // В цикле собираем ТОЛЬКО остальных игроков
        var wizardsParent = GetNodeOrNull<Node>("%Wizards");
        if (wizardsParent == null) return;

		if (_inputMode == InputMode.WizardPlayerSelected)
			World?.ClearSelectionHighlights();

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

		var wizardsParent = GetNodeOrNull<Node>("World/Wizards");
		if (wizardsParent != null)
		{
			_wizards.Clear();
			for (int i = 0; i < wizardsParent.GetChildCount(); i++)
			{
				if (wizardsParent.GetChild(i) is Wizard wizard && wizard != _wizardPlayer)
					_wizards.Add(wizard);
			}
		}

		// Строим заклинания из сессии и раздаём всем магам.
		var session = GetNode<GameSession>("/root/GameSession");
		GD.Print($"[Match] Draft is null: {session.Draft == null}");
		if (session.Draft != null)
		{
			GD.Print($"[Match] SpellIdBySentence: {session.Draft.SpellIdBySentence.Count}");
			foreach (var (s, id) in session.Draft.SpellIdBySentence)
				GD.Print($"  \"{s}\" → {id}");
		}

		Registry?.Build();
		GD.Print($"[Match] Registry is null: {Registry == null}");
		GD.Print($"[Match] Registry.All count: {Registry?.All?.Count ?? -1}");
		if (Registry?.All != null)
			foreach (var (id, spell) in Registry.All)
				GD.Print($"  registry id: \"{id}\" → {spell.SpellName}");

		var spellbook = session.BuildSpellbook(Registry);

		GD.Print($"Spellbook: {spellbook.Count} записей");
		foreach (var (sentence, spell) in spellbook)
			GD.Print($"  \"{sentence}\" → {spell.SpellName}");

		_wizardPlayer.SetSpellbook(spellbook);
		foreach (var w in _wizards) w.SetSpellbook(spellbook);

		// Дефолтный Punishment, если не задан в инспекторе.
		if (_wizardPlayer.Punishment == null)
			_wizardPlayer.Punishment = new Punishment();
		foreach (var w in _wizards)
			if (w.Punishment == null) w.Punishment = _wizardPlayer.Punishment;
	}   // ← закрывает LoadWizards
}
