using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Heal : Magic
{
	[Export] public int HealAmount { get; set; } = 30;
	// Значения зададаются в файле ресурса.

	public override void Cast(CastContext ctx)
	{
		// Лечим цель.
		if (ctx.TargetWizard != null)
		{
			// сделать лечение ctx.TargetWizard.Heal(HealAmount);
			GD.Print($"Heal: {ctx.TargetWizard.Name} исцеляется на {HealAmount} хп.");
			return;
		}
		else
		{
			GD.Print($"не попал исцелением");
		}
	}
}
