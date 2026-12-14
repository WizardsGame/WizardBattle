using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Heal : Magic
{
    [Export] public int HealAmount { get; set; } = 30;
    // Значения зададаются в файле ресурса.

    protected override bool CanTargetSelf => true;
    protected override bool AllowsOccupancy(bool occupied) => occupied;

    public override bool Cast(CastContext ctx)
    {
        if (ctx.TargetWizard is not { IsAlive: true })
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
