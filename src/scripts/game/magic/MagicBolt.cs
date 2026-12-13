using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class MagicBolt : Magic
{
    // Значения зададаются в файле ресурса.

    protected override bool AllowsOccupant(WizardState occupant) => occupant != null;

    public override bool Cast(CastContext ctx)
    {
        if (ctx.TargetWizard != null)
        {
            ctx.TargetWizard.TakeDamage(Damage);
            GD.Print($"MagicBolt: {ctx.TargetWizard.Name} получает {Damage} урона.");
            return true;
        }

        if (!ctx.InBounds(ctx.TargetCell))
        {
            GD.Print("MagicBolt: цель вне карты.");
            return false;
        }

        GD.Print($"MagicBolt: урон {Damage} в клетку ({ctx.TargetCell.X}, {ctx.TargetCell.Y}) — цели нет.");
        return false;
    }
}
