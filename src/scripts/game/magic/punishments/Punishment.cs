using Godot;

namespace WizardBattle.Game;

[GlobalClass]
public partial class Punishment : Magic
{
    // Значения зададаются в файле ресурса.

    public override bool Cast(CastContext ctx)
    {
        // Бьёт самого кастера — классическое наказание.
        ctx.Caster.TakeDamage(Damage);
        GD.Print($" Неверное слово! {ctx.Caster.Name} получает {Damage} урона.");
        return true;
    }
}
