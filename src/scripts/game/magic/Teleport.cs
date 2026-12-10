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

	public override bool Cast(CastContext ctx)
{
    var target = ctx.TargetCell;

    if (!ctx.InBounds(target))
    {
        GD.Print("Teleport: цель вне карты.");
        return false;
    }

    var cell = ctx.CellAt(target);
    if (cell == null || !cell.IsWalkable)
    {
        GD.Print($"Teleport: клетка ({target.X}, {target.Y}) непроходима.");
        return false;
    }

    if (ctx.TargetWizard != null)
    {
        GD.Print("Teleport: клетка занята.");
        return false;
    }

    ctx.Caster.PlaceOnCell(target, ctx.Ground);
    GD.Print($"Teleport: {ctx.Caster.Name} → ({target.X}, {target.Y}).");
    return true;
	}

	//временно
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
