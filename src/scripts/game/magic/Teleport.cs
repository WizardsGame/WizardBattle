using Godot;
using WizardBattle.Maps;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Teleport : Magic
{
    // Значения зададаются в файле ресурса.

    protected override bool AllowsOccupant(Wizard occupant) => occupant == null;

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
}
