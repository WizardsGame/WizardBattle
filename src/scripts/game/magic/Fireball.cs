using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Fireball : Magic
{
	// Значения зададаются в файле ресурса.

	public override bool Cast(CastContext ctx)
	{
		// Если есть конкретная цель — бьём её.
		if (ctx.TargetWizard != null)
		{
			ctx.TargetWizard.TakeDamage(Damage);
			GD.Print($"Fireball: {ctx.TargetWizard.Name} получает {Damage} урона.");
			return true;
		}

		if (!ctx.InBounds(ctx.TargetCell))
		{
			GD.Print("Fireball: цель вне карты.");
			return false;
		}

		// Пример: ищем мага на клетке через WorldRoot
		// Здесь просто логируем, что попали в пустую клетку.
		GD.Print($"Fireball: урон {Damage} в клетку ({ctx.TargetCell.X}, {ctx.TargetCell.Y}).");
		return false;
	}
}
