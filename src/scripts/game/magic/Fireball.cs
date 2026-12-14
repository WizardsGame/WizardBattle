using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Fireball : Magic
{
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
                    !HasLineOfSight(ctx.Map, ctx.TargetCell, pos))
                    continue;

                var target = ctx.FindWizardAt(pos);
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

        // Промах по допустимой клетке тоже расходует слово.
        return true;
    }
}
