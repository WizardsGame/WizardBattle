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

	// Единый контракт: каст по клетке или по игроку.
	// Абстрактный метод — наследники обязаны реализовать.
	public abstract void Cast(Wizard caster, Vector2I targetCell, Wizard? targetWizard = null);
}
