using Godot;
using System;
using System.Collections.Generic;
using WizardBattle.Maps;

namespace WizardBattle.Game;

public enum SpellType
{
    POSITIVE,   // баффы, лечение
    NEGATIVE,   // урон, дебаффы
    NEUTRAL,    // телепорт, утилита
    PUNISHMENT	// наказание за неправильно введёное слово
}

[GlobalClass]
public abstract partial class Magic : Resource
{
    [Export] public string Id { get; set; }
    [Export] public string SpellName { get; set; } = "Заклинание";
    [Export] public string Description { get; set; } = "Описание";
    [Export] public SpellType Type { get; set; } = SpellType.NEUTRAL;
    [Export] public int Damage { get; set; } = 0;
    [Export] public int Range { get; set; } = 1;
    [Export] public int AreaRadius { get; set; } = 0; // 0 поумолчанию, чтоб каст шёл только в текущей клетке, >0 уже появится площадь
    [Export] public bool IgnoresLineOfSight { get; set; } = false; //отвечает за прямой зрительный контакт для каста

    public abstract bool Cast(CastContext ctx);

    protected virtual bool CanTargetSelf => false;
    protected virtual bool AllowsOccupancy(bool occupied) => true;

    // Один набор правил для подсветки по снимку и проверки цели на хосте.
    public virtual bool CanTarget(MapData map, Vector2I origin, Vector2I cell, bool occupied)
    {
        if (!map.IsWithinBoundary(cell) || !map.Cells[cell.X, cell.Y].IsWalkable)
            return false;

        int distance = Math.Abs(cell.X - origin.X) + Math.Abs(cell.Y - origin.Y);
        return distance <= Range && (distance != 0 || CanTargetSelf) &&
            AllowsOccupancy(occupied) && (IgnoresLineOfSight || HasLineOfSight(map, origin, cell));
    }

    public HashSet<Vector2I> GetTargets(MapData map, Vector2I origin, IReadOnlySet<Vector2I> occupied)
    {
        var result = new HashSet<Vector2I>();
        for (int dy = -Range; dy <= Range; dy++)
        {
            for (int dx = -Range; dx <= Range; dx++)
            {
                var cell = origin + new Vector2I(dx, dy);
                if (CanTarget(map, origin, cell, occupied.Contains(cell)))
                    result.Add(cell);
            }
        }
        return result;
    }

    protected static bool HasLineOfSight(MapData map, Vector2I from, Vector2I to)
    {
        if (from == to) return true;

        // Алгоритм Брезенхэма по клеткам.
        int x0 = from.X, y0 = from.Y;
        int x1 = to.X, y1 = to.Y;

        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;

        int x = x0, y = y0;

        while (true)
        {
            if (x == x1 && y == y1) return true;   // дошли до цели

            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }

            if (x == x1 && y == y1) return true;

            // Проверяем промежуточную клетку (не старт и не цель).
            if (!map.IsWithinBoundary(new Vector2I(x, y))) return false;

            var cell = map.Cells[x, y];

            // Ямы (VoidCell) — не препятствие для огня, но стены — да.
            if (cell is WallCell) return false;
        }
    }
}
