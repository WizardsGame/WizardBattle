using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using WizardBattle.Lessons;
using WizardBattle.Maps;
using WizardBattle.Session;

namespace WizardBattle.Game;

// Правила матча на хосте. Идентификатор игрока передаёт вызывающая сторона.
internal sealed class MatchController
{
    // TODO: заменить тестовое количество экземпляров правилами спавна слов.
    private const int PickupCopiesPerWord = 5;
    private const int SpawnAttempts = 100;

    private readonly SpellRegistry _registry;
    private readonly LobbySettings _settings;
    private readonly IReadOnlyDictionary<int, string> _connectedPlayers;
    private readonly Dictionary<int, WizardState> _wizards = new();
    private readonly Dictionary<int, CastResolver> _resolvers = new();
    private readonly Dictionary<Vector2I, string> _pickups = new();
    private int _eliminationOrder;
    private MatchSnapshot _finalSnapshot;

    public MapData Map { get; }
    public TurnManager Turns { get; }
    public IReadOnlyDictionary<int, WizardState> Wizards => _wizards;
    public IReadOnlyDictionary<Vector2I, string> Pickups => _pickups;

    public MatchSnapshot CreateSnapshot() => _finalSnapshot ?? BuildSnapshot(null);

    private MatchSnapshot BuildSnapshot(MatchResult result) => new(
        Map.Id,
        _settings,
        new TurnSnapshot(Turns.Round, Turns.ActivePlayerId, Turns.HasMoved, Turns.HasCast,
            Turns.TurnSecondsLeft, Turns.IsWriting ? Turns.WriteSecondsLeft : null),
        _wizards.Select(pair =>
        {
            var wizard = pair.Value;
            return new WizardSnapshot(pair.Key, wizard.Name, wizard.CurPosition.X, wizard.CurPosition.Y,
                wizard.Health, wizard.MaxHealth, _connectedPlayers.ContainsKey(pair.Key),
                wizard.EliminationOrder, wizard.EliminationReason);
        }).ToArray(),
        _pickups.Select(pair => new PickupSnapshot(pair.Value, pair.Key.X, pair.Key.Y)).ToArray(),
        result);

    public static MapData LoadArena(string[] paths, int index)
    {
        if (paths is null || paths.Length == 0)
            throw new InvalidOperationException("Список ArenaPaths пуст.");
        if (index < -1 || index >= paths.Length)
            throw new InvalidOperationException("ArenaIndex должен быть -1 или индексом из ArenaPaths.");

        return new MapLoader().Load(paths[index == -1 ? Random.Shared.Next(paths.Length) : index]);
    }

    public MatchController(MapData map, IReadOnlyDictionary<int, string> players, LobbySettings settings,
        SpellRegistry registry, SessionLesson lesson)
    {
        Map = map;
        _settings = settings;
        // Состав магов фиксируем при первом ходе, подключения отслеживаем до конца матча.
        _connectedPlayers = players;
        _registry = registry;
        registry?.Build();

        var cells = new List<Vector2I>();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (map.Cells[x, y].IsWalkable)
                    cells.Add(new Vector2I(x, y));

        if (cells.Count < players.Count)
            throw new InvalidOperationException("На карте недостаточно мест для игроков.");

        var starts = ChooseStarts(cells.ToArray(), players.Count, registry?.Get("fireball")?.Range ?? 0);
        int index = 0;
        foreach (var (id, name) in players)
        {
            var cell = starts[index++];
            _wizards.Add(id, new WizardState(name, cell, settings.PlayerSpeed));
            if (lesson != null && registry != null)
                _resolvers.Add(id, new CastResolver(lesson, registry));
        }

        Turns = new TurnManager(settings.MaxRound, settings.TimePerTurn, settings.TimeToWrite,
            id => _connectedPlayers.ContainsKey(id) && _wizards[id].IsAlive);

        if (lesson != null && registry != null)
            SpawnPickups(lesson, cells.Except(starts).ToArray());
    }

    private static Vector2I[] ChooseStarts(Vector2I[] cells, int count, int range)
    {
        if (count == 0) return [];
        if (count == 1)
            return [cells.Contains(Vector2I.One) ? Vector2I.One : cells[0]];

        // Если карта тесная, оставляем вариант с наибольшим расстоянием до ближайшего соседа.
        int bestDistance = 0;
        Vector2I[] best = [];
        for (int attempt = 0; attempt < SpawnAttempts; attempt++)
        {
            Random.Shared.Shuffle(cells.AsSpan());
            int nearest = int.MaxValue;
            for (int i = 1; i < count && nearest > bestDistance; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    var delta = (cells[i] - cells[j]).Abs();
                    nearest = Math.Min(nearest, delta.X + delta.Y);
                }
            }

            if (nearest <= bestDistance) continue;
            best = cells[..count];
            bestDistance = nearest;
            if (nearest > range) break;
        }
        return best;
    }

    private void SpawnPickups(SessionLesson lesson, Vector2I[] cells)
    {
        Random.Shared.Shuffle(cells.AsSpan());
        var words = lesson.SentencesByWord
            .Where(entry => entry.Value.Any(reference => CastResolver.IsAvailable(lesson, _registry, reference)))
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
                _pickups.Add(cells[index++], word);
            }
        }
    }

    public IEnumerable<InventoryWordData> InventoryFor(int playerId) =>
        _resolvers.TryGetValue(playerId, out var resolver) ? resolver.Inventory : [];

    public void StartTurns()
    {
        if (Turns.Round != 0) return;
        RemoveAbsentPlayers();
        Turns.Start(_wizards.Keys);
        ProcessEliminations();
    }

    private void RemoveAbsentPlayers()
    {
        // Кто не дождался старта, не занимает место в очереди и итоговой таблице.
        foreach (int id in _wizards.Keys.Except(_connectedPlayers.Keys).ToArray())
        {
            _wizards.Remove(id);
            _resolvers.Remove(id);
        }
    }

    public bool TryEndTurn(int playerId, int round)
    {
        if (Turns.Round != round || !Turns.TryEndTurn(playerId)) return false;
        CheckRoundLimit();
        return true;
    }

    public bool TryExpireTurn()
    {
        if (!Turns.TryExpireTurn()) return false;
        CheckRoundLimit();
        return true;
    }

    private void CheckRoundLimit()
    {
        if (Turns.ActivePlayerId == null && Turns.Round >= _settings.MaxRound)
            Finish(MatchEndReason.RoundLimit);
    }

    public int? OnPlayersChanged()
    {
        if (Turns.Round == 0)
        {
            RemoveAbsentPlayers();
            return null;
        }

        ProcessEliminations();
        if (Turns.ActivePlayerId is not int casterId || Turns.Challenge is not { } challenge)
            return null;

        // Для заклинаний по области пустая клетка может оставаться допустимой целью.
        var context = BuildContext(_wizards[casterId], challenge.TargetCell);
        if (_resolvers[casterId].CanStart(challenge.ChallengeId, context)) return null;

        Turns.FinishChallenge(spent: false);
        return casterId;
    }

    private void ProcessEliminations()
    {
        if (_finalSnapshot != null) return;
        // Все погибшие от одного действия выбывают одновременно, независимо от порядка обхода клеток.
        int? order = null;
        foreach (var (id, wizard) in _wizards)
        {
            if (wizard.EliminationOrder != null || (wizard.IsAlive && _connectedPlayers.ContainsKey(id)))
                continue;

            order ??= ++_eliminationOrder;
            wizard.Eliminate(order.Value, wizard.IsAlive ? EliminationReason.Disconnected : EliminationReason.Death);
            _resolvers.Remove(id);
        }

        int alive = _wizards.Values.Count(w => w.IsAlive);
        if (_connectedPlayers.Count == 0)
            Finish(MatchEndReason.AllDisconnected);
        else if (alive == 0)
            Finish(MatchEndReason.AllEliminated);
        // При запуске с одним магом оставляем возможность играть до лимита раундов.
        else if (alive == 1 && _wizards.Count > 1)
            Finish(MatchEndReason.LastWizardStanding);
        else if (Turns.SkipUnavailablePlayer())
            CheckRoundLimit();
    }

    private void Finish(MatchEndReason reason)
    {
        Turns.Stop();
        // Живые идут по убыванию HP, затем выбывшие от последнего к первому.
        // Одинаковый результат даёт общее место, например 1, 2, 2, 4.
        var groups = _wizards
            .OrderByDescending(pair => pair.Value.Health)
            .ThenByDescending(pair => pair.Value.EliminationOrder)
            .GroupBy(pair => (pair.Value.Health, pair.Value.EliminationOrder));
        var standings = new List<PlayerStanding>();
        foreach (var group in groups)
        {
            int place = standings.Count + 1;
            foreach (var player in group)
                standings.Add(new PlayerStanding(player.Key, place));
        }

        int? winnerId = reason == MatchEndReason.LastWizardStanding ? standings[0].PlayerId : null;
        // Выход из комнаты после финала не должен менять результат или HP победителя.
        _finalSnapshot = BuildSnapshot(new MatchResult(reason, winnerId, standings.ToArray()));
    }

    private WizardState FindWizardAt(Vector2I cell) =>
        _wizards.Values.FirstOrDefault(wizard => wizard.IsAlive && wizard.CurPosition == cell);

    private MovementRange GetMovementRange(WizardState wizard) =>
        new(Map, wizard.CurPosition, wizard.Speed, cell => FindWizardAt(cell) != null);

    public bool TryMove(int playerId, Vector2I target, out bool collected)
    {
        collected = false;
        // Предпросмотр мог устареть, поэтому проверяем достижимость по текущей карте.
        if (!Turns.CanMove(playerId) || !_wizards.TryGetValue(playerId, out var wizard) ||
            !Map.IsWithinBoundary(target) || !GetMovementRange(wizard).Cells.ContainsKey(target))
            return false;

        wizard.CurPosition = target;
        Turns.RecordMove();
        collected = TryCollect(playerId, target);
        return true;
    }

    private bool TryCollect(int playerId, Vector2I cell) =>
        _pickups.TryGetValue(cell, out var word) && _resolvers[playerId].TryCollect(word) && _pickups.Remove(cell);

    private CastContext BuildContext(WizardState caster, Vector2I cell) => new()
    {
        Caster = caster,
        TargetCell = cell,
        TargetWizard = FindWizardAt(cell),
        Map = Map,
        FindWizardAt = FindWizardAt
    };

    public bool TryStartChallenge(int playerId, int round, string challengeId, Vector2I target)
    {
        if (Turns.Round != round || !Turns.CanCast(playerId) ||
            !_resolvers.TryGetValue(playerId, out var resolver) || !Map.IsWithinBoundary(target) ||
            !resolver.CanStart(challengeId, BuildContext(_wizards[playerId], target))) return false;

        // Цель фиксирует хост. Черновик ответа не включаем в публичный снимок.
        return Turns.TryStartChallenge(playerId, new CastRequest(challengeId, string.Empty, target));
    }

    public CastResult? ResolveChallenge()
    {
        ProcessEliminations();
        if (Turns.ActivePlayerId is not int playerId ||
            Turns.Challenge is not { } request) return null;

        var caster = _wizards[playerId];
        var result = CastResult.ConfigurationError();
        try
        {
            result = _resolvers[playerId].Submit(request, BuildContext(caster, request.TargetCell));
            if (caster.IsAlive && result.Outcome == CastOutcome.Applied)
                TryCollect(playerId, caster.CurPosition);
        }
        catch (Exception exception)
        {
            GD.PushError($"Ошибка применения заклинания игрока {playerId}: {exception}");
        }
        finally
        {
            Turns.FinishChallenge(result.Outcome is CastOutcome.Applied or CastOutcome.Miscast);
            ProcessEliminations();
        }
        return result;
    }
}
