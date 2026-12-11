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
	SelectWordForSpell,   // ждём выбор слова из инвентаря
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

	private HashSet<Vector2I> _highlightedTargets = new();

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

			_leftPanel = GetNodeOrNull<MatchLeftPanel>("%LeftPanel");
			if (_leftPanel != null)
			{
				_leftPanel.InventoryWordSelected += OnInventoryWordSelected;
				_leftPanel.MovementRequested += OnMovementRequested;
				_leftPanel.SpellRequested += OnSpellRequested;
			}

			if (Registry == null)
			{
				GD.PushError("Match: Registry не назначен в инспекторе!");
			}
			else
			{
				Registry.Build();
				if (Registry.All == null || Registry.All.Count == 0)
					GD.PushError("Match: Registry пуст после Build().");
				else
					GD.Print($"[Match] Registry содержит {Registry.All.Count} заклинаний.");
			}

			SpawnPickups();
			RefreshInventory();   // пустой инвентарь
			LogSpawnedPickups();  // временно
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

	private MatchLeftPanel _leftPanel;

	private CastRequest? _pendingRequest;

	// Данные задания, которые видит клиент.
	public void SetChallenge(ChallengeView challenge)
	{
		// Пока храним только id и маску; при касте клиент пришлёт CastRequest.
		_currentChallenge = challenge;
	}

	private ChallengeView? _currentChallenge;

	// Клиент восстановил предложение и выбрал цель — отправляем на хост.
	public void BeginCast(CastRequest request)
	{
		if (_wizardPlayer == null) return;

		_pendingRequest = request;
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
				TryCollectPickupAt(clickedCell);
				GD.Print($"Построен путь длиной в {path.Count} шагов. Конечная цель: {clickedCell}");
				foreach (var pos in path)
				{
					GD.Print($"({pos})->");
				}

				ChangeInputMode(InputMode.Default);
				break;

			case InputMode.CastingSpell:
			{
				if (_selectedWizard == null || _pendingRequest == null) break;

				// Цель — клетка, по которой кликнули.
				var request = _pendingRequest.Value with { TargetCell = clickedCell };
				var result = HandleCast(request);

				GD.Print($"CastResult: {result.Outcome}, spellId = {result.SpellId ?? "<none>"}");

				// Удаляем использованное заклинание из инвентаря.
				if (result.Outcome == CastOutcome.Applied || result.Outcome == CastOutcome.Miscast)
				{
					var lesson = GetNode<GameSession>("/root/GameSession")?.Lesson;
					var usedSpellId = lesson?.GetSpellId(request.ChallengeId);
					if (!string.IsNullOrEmpty(usedSpellId))
						ConsumeSpell(usedSpellId);
				}

				_pendingRequest = null;
				ChangeInputMode(InputMode.Default);
				break;
			}
		}
	}

	private CastResult HandleCast(CastRequest request)
	{
		// 1. Задание должно быть выдано этому игроку.
		var lesson = GetNode<GameSession>("/root/GameSession")?.Lesson;
		if (lesson == null)
			return CastResult.ConfigurationError();

		var reference = lesson.GetReference(request.ChallengeId); // эталон с #...#, неизменяемый
		if (reference == null)
		{
			GD.PushError($"HandleCast: ChallengeId \"{request.ChallengeId}\" не найден.");
			return CastResult.ConfigurationError();
		}

		var correctForm = SessionLesson.ExtractBlank(reference);   // только хост
		if (correctForm == null) return CastResult.ConfigurationError();

		bool correct = string.Equals(request.SubmittedSentence, correctForm, StringComparison.Ordinal);

		// 3. Ответ верный — ищем заклинание по id из урока.
		var spellId = lesson.GetSpellId(request.ChallengeId);
		GD.Print($"[HandleCast] Registry is null: {Registry == null}");
		GD.Print($"[HandleCast] Registry.All is null: {Registry?.All == null}");
		GD.Print($"[HandleCast] spellId: \"{spellId}\"");
		var spell = Registry?.Get(spellId);
		if (spell == null)
		{
			GD.PushError($"HandleCast: заклинание \"{spellId}\" не найдено в реестре (ChallengeId \"{request.ChallengeId}\").");
			return CastResult.ConfigurationError();
		}

		// 4. Проверка допустимости цели — до применения эффекта.
		if (!_highlightedTargets.Contains(request.TargetCell))
		{
			GD.Print($"HandleCast: клетка ({request.TargetCell.X},{request.TargetCell.Y}) вне зоны видимости — отклонено.");
			return CastResult.Rejected(spell.Id);
		}

		// 5. Применение эффекта
		var ctx = BuildCastContext(_selectedWizard, request.TargetCell);
		bool applied = spell.Cast(ctx);

		return applied ? CastResult.Applied(spell.Id) : CastResult.Rejected(spell.Id);
	}

	private void OnInventoryWordSelected(string spellId, string spellName)
	{
		// Реагируем только в режиме выбора слова.
		if (_inputMode != InputMode.SelectWordForSpell) return;
		if (_selectedWizard == null) return;

		var lesson = GetNode<GameSession>("/root/GameSession")?.Lesson;
		var challenge = lesson?.GetChallengeBySpellId(spellId);
		if (challenge == null)
		{
			GD.PushError($"Match: нет задания для \"{spellId}\".");
			ChangeInputMode(InputMode.Default);
			return;
		}

		var reference = challenge.Value.Reference;
		var masked = lesson.GetMaskedSentence(reference);   // "The quick brown fox _____ over..."
		GD.Print($"Задание: \"{masked}\"");

		// Заглушка: SubmittedSentence = правильная форма (позже — ввод игрока).
		// Для клиента это должно быть введённое значение, не из #...#.
		var submitted = SessionLesson.ExtractBlank(reference);   // "jumps" — только для заглушки

		_pendingRequest = new CastRequest(reference, submitted, Vector2I.Zero);

		var spell = Registry.Get(spellId);
		if (spell == null)
		{
			GD.PushError($"Match: заклинание \"{spellId}\" не найдено.");
			ChangeInputMode(InputMode.Default);
			return;
		}
		// Строим контекст «как будто цель — текущая клетка кастера», чтобы GetTargets знал кастера и карту.
		var ctx = BuildCastContext(_selectedWizard, _selectedWizard.CurPosition);
		var targets = spell.GetTargets(ctx);

		_highlightedTargets = new HashSet<Vector2I>(targets.Keys);
		World.ShowHighlight(targets);

		ChangeInputMode(InputMode.CastingSpell);
	}

	private void OnMovementRequested()
	{
		// Кнопка «Движение» — вход в режим выбора клетки для перемещения.
		if (_wizardPlayer == null) return;
		BeginWizardSelection(_wizardPlayer);
	}

	private void OnSpellRequested()
	{
		if (_wizardPlayer == null) return;
		_selectedWizard = _wizardPlayer;
		ChangeInputMode(InputMode.SelectWordForSpell);
		GD.Print("Match: выберите слово из инвентаря.");
	}

	private CastContext BuildCastContext(Wizard caster, Vector2I targetCell)
	{
		Wizard targetWizard =
			targetCell == _wizardPlayer.CurPosition ? _wizardPlayer :
			_wizards.Find(w => w.CurPosition == targetCell);

		return new CastContext
		{
			Caster = caster,
			TargetCell = targetCell,
			TargetWizard = targetWizard,
			Map = CurrentMap,
			Ground = World.Ground,
			WorldRoot = World
		};
	}

	private bool InBounds(Vector2I c) =>
		c.X >= 0 && c.Y >= 0 && c.X < CurrentMap.Width && c.Y < CurrentMap.Height;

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

		// В цикле собираем ТОЛЬКО остальных игроков
	private void ChangeInputMode(InputMode nextMode)
	{
		if (_inputMode == InputMode.WizardPlayerSelected ||
		_inputMode == InputMode.CastingSpell)
		{
			World?.ClearSelectionHighlights();
			_highlightedTargets.Clear();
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
	}

	private readonly List<WordPickup> _pickups = new();
	private readonly List<WordPickup> _collected = new();   // собранные

	private void SpawnPickups()
	{
		var lesson = GetNode<GameSession>("/root/GameSession")?.Lesson;
		if (lesson == null) return;

		var parent = World?.GetNodeOrNull<Node>("Pickups");
		if (parent == null) { GD.PushError("Match: нет World/Pickups."); return; }

		var occupied = new HashSet<Vector2I> { _wizardPlayer.CurPosition };
		foreach (var w in _wizards) occupied.Add(w.CurPosition);

		foreach (var (spellId, spell) in Registry.All)
		{
			var challenge = lesson.GetChallengeBySpellId(spellId);
			if (challenge == null) continue;

			var cell = FindFreeCell(occupied);
			if (cell == null) { GD.PushWarning($"Нет клетки для \"{spell.SpellName}\"."); continue; }

			var pickup = new WordPickup();
			pickup.Setup(spellId, spell.SpellName, challenge.Value.Word, cell.Value, World.Ground);
			parent.AddChild(pickup);
			_pickups.Add(pickup);
			occupied.Add(cell.Value);
		}
	}

	private Vector2I? FindFreeCell(HashSet<Vector2I> occupied)
	{
		for (int i = 0; i < 500; i++)
		{
			var pos = new Vector2I(
				GD.RandRange(0, CurrentMap.Width - 1),
				GD.RandRange(0, CurrentMap.Height - 1));
			if (!CurrentMap.IsWithinBoundary(pos)) continue;
			if (!CurrentMap.Cells[pos.X, pos.Y].IsWalkable) continue;
			if (occupied.Contains(pos)) continue;
			return pos;
		}
		return null;
	}

	private void TryCollectPickupAt(Vector2I cell)
	{
		var pickup = _pickups.Find(p => !p.Collected && p.CurPosition == cell);
		if (pickup == null) return;

		pickup.Collect();
		_collected.Add(pickup);
		RefreshInventory();
		GD.Print($"Подобрано: {pickup.SpellName} (слово: {pickup.Word})");
	}

	private void RefreshInventory()
	{
		_leftPanel?.SetWords(_collected.Select(p => (p.SpellId, p.SpellName)));
	}

	//временно
	private void LogSpawnedPickups()
	{
		if (_pickups.Count == 0)
		{
			GD.PushWarning("Match: ни один пикап не заспавнен.");
			return;
		}

		GD.Print($"[Match] Заспавнено пикапов: {_pickups.Count}");
		foreach (var p in _pickups)
		{
			GD.Print($"  \"{p.SpellName}\" (spellId: {p.SpellId}, word: \"{p.Word}\") → клетка ({p.CurPosition.X}, {p.CurPosition.Y})");
		}
	}

	private void ConsumeSpell(string spellId)
	{
		if (string.IsNullOrEmpty(spellId)) return;

		var pickup = _collected.Find(p => p.SpellId == spellId);
		if (pickup == null)
		{
			GD.Print($"ConsumeSpell: \"{spellId}\" не найден в собранных — пропуск.");
			return;
		}

		_collected.Remove(pickup);
		RefreshInventory();
		GD.Print($"Заклинание \"{pickup.SpellName}\" удалено из инвентаря.");
	}
}
