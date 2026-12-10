using Godot;
using System;
using System.Collections.Generic;

namespace WizardBattle.Game;

public enum SpellType {
	POSITIVE,	// баффы, лечение
	NEGATIVE,	// урон, дебаффы
	NEUTRAL,	// телепорт, утилита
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

	public abstract bool Cast(CastContext ctx);

	// Клетки, которые заклинание может выбрать целью.
	// По умолчанию — манхэттен-радиус Range, проходимые, не занятые.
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
				if (dist == 0 || dist > Range) continue;

				var pos = origin + new Vector2I(dx, dy);
				if (!ctx.InBounds(pos)) continue;

				var cell = ctx.Map.Cells[pos.X, pos.Y];
				if (!cell.IsWalkable) continue;
				if (ctx.TargetWizard != null && ctx.TargetWizard.CurPosition == pos) { /* цель-маг допустима */ }
				result[pos] = dist;
			}
		}
		return result;
	}
}
