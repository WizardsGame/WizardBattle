using Godot;
using System.Collections.Generic;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Fireball : Magic
{
    // Значения зададаются в файле ресурса.

    public override Dictionary<Vector2I, int> GetTargets(CastContext ctx)
    {
        return base.GetTargets(ctx);   // манхэттен-радиус из Magic
    }

    public override bool Cast(CastContext ctx)
    {
        if (!ctx.InBounds(ctx.TargetCell))
        {
            GD.Print("Fireball: цель вне карты.");
            return false;
        }

        int hitCount = 0;
        int r = AreaRadius;

        for (int dy = -r; dy <= r; dy++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                //не самая лучшая идея, но по сути площадь поражения это круг
                if (dx * dx + dy * dy > r * r) continue;

                var pos = ctx.TargetCell + new Vector2I(dx, dy);
                if (!ctx.InBounds(pos)) continue;

                // Видимость от центра взрыва, а не от кастера.
                if (!IgnoresLineOfSight &&
                !HasLineOfSight(ctx, ctx.TargetCell, pos))
                    continue;

                var target = FindWizardAt(ctx, pos);
                if (target == null) continue;

                target.TakeDamage(Damage);
                hitCount++;
                GD.Print($"Fireball: {target.Name} получает {Damage} урона в ({pos.X}, {pos.Y}).");
            }
        }

        if (hitCount == 0)
        {
            GD.Print($"Fireball: урон {Damage} в область вокруг ({ctx.TargetCell.X}, {ctx.TargetCell.Y}) — целей нет.");
        }

        return hitCount > 0;   // применено, только если кого-то задело
    }

    private static Wizard FindWizardAt(CastContext ctx, Vector2I pos)
    {
        if (ctx.WorldRoot == null) return null;

        // Ищем Wizard среди детей WorldRoot
        var wizards = ctx.WorldRoot.GetNodeOrNull<Node>("%Wizards") ?? ctx.WorldRoot;
        foreach (var child in wizards.GetChildren())
            if (child is Wizard w && w.CurPosition == pos)
                return w;

        return null;
    }
}