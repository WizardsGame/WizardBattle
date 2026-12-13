using Godot;
using System;
using System.Collections.Generic;
using WizardBattle.Maps;

namespace WizardBattle.Game;

// Результат одного расчёта. Предпросмотр пути не меняет состояние матча.
internal sealed class MovementRange
{
    private readonly Vector2I _origin;
    private readonly Dictionary<Vector2I, Vector2I> _cameFrom = new();
    public Dictionary<Vector2I, int> Cells { get; } = new();

    public MovementRange(MapData map, WizardState wizard, Func<Vector2I, WizardState> findWizardAt)
    {
        _origin = wizard.CurPosition;
        var weights = new Dictionary<Vector2I, int>();
        var openSet = new List<(Vector2I Pos, int Cost)>();

        Cells[_origin] = 0;
        weights[_origin] = map.Cells[_origin.X, _origin.Y].Weight;
        openSet.Add((_origin, 0));

        var directions = new Vector2I[]
        {
            new(0, 1), new(0, -1), new(1, 0), new(-1, 0)
        };

        while (openSet.Count > 0)
        {
            // Сортируем: сначала меньшая стоимость хода, при равенстве — больший вес
            openSet.Sort((a, b) =>
            {
                int costCompare = a.Cost.CompareTo(b.Cost);
                if (costCompare != 0) return costCompare;

                int weightA = weights.ContainsKey(a.Pos) ? weights[a.Pos] : 0;
                int weightB = weights.ContainsKey(b.Pos) ? weights[b.Pos] : 0;
                return weightB.CompareTo(weightA);
            });

            var current = openSet[0];
            openSet.RemoveAt(0);

            if (current.Cost > wizard.Speed) continue;

            foreach (var dir in directions)
            {
                var neighborPos = current.Pos + dir;

                if (!map.IsWithinBoundary(neighborPos)) continue;

                var cell = map.Cells[neighborPos.X, neighborPos.Y];

                if (!cell.IsWalkable) continue;

                // Проверка, не занята ли клетка другими игроками
                if (findWizardAt(neighborPos) != null)
                    continue;

                int newCost = current.Cost + cell.SpeedCost;
                int newWeight = weights[current.Pos] + cell.Weight;

                if (newCost <= wizard.Speed)
                {
                    bool isBetterPath = !Cells.ContainsKey(neighborPos) ||
                                        newCost < Cells[neighborPos] ||
                                        (newCost == Cells[neighborPos] && newWeight > weights[neighborPos]);

                    if (isBetterPath)
                    {
                        Cells[neighborPos] = newCost;
                        weights[neighborPos] = newWeight;
                        _cameFrom[neighborPos] = current.Pos; // Запоминаем шаг для восстановления пути
                        openSet.Add((neighborPos, newCost));
                    }
                }
            }
        }

        Cells.Remove(_origin); // Исключаем стартовую клетку
    }


    // Восстанавливает и возвращает список клеток пути от текущей позиции до целевой.
    public List<Vector2I> GetPathTo(Vector2I targetCell)
    {
        var path = new List<Vector2I>();
        if (!Cells.ContainsKey(targetCell)) return path;

        var current = targetCell;
        while (current != _origin)
        {
            path.Add(current);
            if (_cameFrom.TryGetValue(current, out var next))
            {
                current = next;
            }
            else
            {
                break;
            }
        }
        path.Reverse(); // Переворачиваем, чтобы путь шел от старта к цели
        return path;
    }
}
