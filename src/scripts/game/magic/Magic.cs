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
    protected virtual bool AllowsOccupant(WizardState occupant) => true;

    // Учитываем дальность, видимость и требования конкретного эффекта к цели.
    public virtual Dictionary<Vector2I, int> GetTargets(CastContext ctx)
    {
        var result = new Dictionary<Vector2I, int>();
        if (ctx?.Caster == null || ctx.Map == null) return result;

        var origin = ctx.Caster.CurPosition;

        for (int dy = -Range; dy <= Range; dy++)
        {
            for (int dx = -Range; dx <= Range; dx++)
            {
                int dist = Math.Abs(dx) + Math.Abs(dy);
                if (dist > Range || (dist == 0 && !CanTargetSelf)) continue;

                var pos = origin + new Vector2I(dx, dy);
                if (!ctx.InBounds(pos)) continue;

                var cell = ctx.Map.Cells[pos.X, pos.Y];
                if (!cell.IsWalkable || !AllowsOccupant(ctx.FindWizardAt(pos))) continue;

                if (!IgnoresLineOfSight && !HasLineOfSight(ctx, origin, pos)) continue;
                result[pos] = dist;
            }
        }
        return result;
    }

    protected static bool HasLineOfSight(CastContext ctx, Vector2I from, Vector2I to)
    {
        if (ctx?.Map == null) return false;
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
            if (!ctx.InBounds(new Vector2I(x, y))) return false;

            var cell = ctx.CellAt(new Vector2I(x, y));

            // Ямы (VoidCell) — не препятствие для огня, но стены — да.
            if (cell is WallCell) return false;
        }
    }
}
