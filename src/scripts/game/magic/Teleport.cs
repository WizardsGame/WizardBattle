// пока не работает, не трогать
using Godot;
using WizardBattle.Maps;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Teleport : Magic
{
	public Teleport()
	{
		SpellName = "Телепорт";
		Description = "Мгновенно перемещает мага в указанную клетку.";
		Type = SpellType.NEUTRAL;
		Damage = 0;
	}

	public override void Cast(CastContext ctx)
	{
		var target = ctx.TargetCell;

		// 1. В пределах карты?
		if (!ctx.InBounds(target))
		{
			GD.Print("Teleport: цель вне карты.");
			return;
		}

		// 2. Клетка проходима?
		var cell = ctx.CellAt(target);
		if (!IsWalkable(cell))
		{
			GD.Print($"Teleport: клетка ({target.X}, {target.Y}) непроходима.");
			return;
		}

		// 3. На клетке уже кто-то стоит?
		if (ctx.TargetWizard != null)
		{
			GD.Print("Teleport: клетка занята.");
			return;
		}

		// 4. Перемещаем кастера.
		ctx.Caster.PlaceOnCell(target, ctx.Ground);
		GD.Print($"Teleport: {ctx.Caster.Name} → ({target.X}, {target.Y}).");
	}

	private static bool IsWalkable(VirtualCell cell)
	{
		// Подстрой под свою модель клеток.
		// Если у VirtualCell есть свойство Walkable/Passable — используй его.
		// Ниже — пример для типичной иерархии.
		return cell switch
		{
			FloorCell => true,
			WallCell => false,
			_ => true // по умолчанию считаем проходимой
		};
	}
}
