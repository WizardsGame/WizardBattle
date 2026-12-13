using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Heal : Magic
{
    [Export] public int HealAmount { get; set; } = 30;
    // Значения зададаются в файле ресурса.

    protected override bool CanTargetSelf => true;
    protected override bool AllowsOccupant(WizardState occupant) => occupant != null;

    public override bool Cast(CastContext ctx)
    {
        if (ctx.TargetWizard == null)
        {
            GD.Print($"не попал исцелением");
            return false;
        }
        else
        {
            ctx.TargetWizard.Heal(HealAmount);
            GD.Print($"Heal: {ctx.TargetWizard.Name} исцеляется на {HealAmount} хп.");
            return true;
        }
    }
}
