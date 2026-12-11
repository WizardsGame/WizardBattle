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

		// Область 3x3 с центром в TargetCell.
        int hitCount = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                var pos = ctx.TargetCell + new Vector2I(dx, dy);
                if (!ctx.InBounds(pos)) continue;

                var target = FindWizardAt(ctx, pos);
                if (target == null) continue;

                target.TakeDamage(Damage);
                hitCount++;
                GD.Print($"Fireball: {target.Name} получает {Damage} урона в ({pos.X}, {pos.Y}).");
            }
        }

        if (hitCount == 0)
        {
            GD.Print($"Fireball: урон {Damage} в область 3x3 вокруг ({ctx.TargetCell.X}, {ctx.TargetCell.Y}) — целей нет.");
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