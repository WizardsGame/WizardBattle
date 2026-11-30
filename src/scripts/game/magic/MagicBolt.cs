using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class MagicBolt : Magic
{
	// Значения зададаются в файле ресурса.
	
	public override void Cast(CastContext ctx)
	{
		// Если есть конкретная цель — бьём её.
		if (ctx.TargetWizard != null)
		{
			ctx.TargetWizard.TakeDamage(Damage);
			GD.Print($"MagicBolt: {ctx.TargetWizard.Name} получает {Damage} урона.");
			return;
		}

		// Иначе — урон по клетке (если там кто-то есть).
		if (!ctx.InBounds(ctx.TargetCell)) return;

		// Пример: ищем мага на клетке через WorldRoot
		// Здесь просто логируем, что попали в пустую клетку.
		GD.Print($"MagicBolt: урон {Damage} в клетку ({ctx.TargetCell.X}, {ctx.TargetCell.Y}).");
	}
}
