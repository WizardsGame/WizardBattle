// Magic.cs
using Godot;
using System;

namespace WizardBattle.Game;

public enum SpellType {
	POSITIVE,	// баффы, лечение
	NEGATIVE,	// урон, дебаффы
	NEUTRAL,	// телепорт, утилита
	PUNISHMENT	// наказание за неправильно введёное слово
}

[GlobalClass]
public abstract partial class Magic : Resource
{
	[Export] public string SpellName { get; set; } = "Заклинание";
    [Export] public string Description { get; set; } = "Описание";
    [Export] public SpellType Type { get; set; } = SpellType.NEUTRAL;
    [Export] public int Damage { get; set; } = 0;

    public abstract void Cast(CastContext ctx);
}
