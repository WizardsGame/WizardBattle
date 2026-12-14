using System;
using Godot;

namespace WizardBattle.Game;

// Состояние мага в клетках карты, независимо от его узла в сцене.
public sealed class WizardState(string name, Vector2I position, int speed)
{
    public string Name { get; } = name;
    public Vector2I CurPosition { get; internal set; } = position;
    public int Speed { get; } = speed;
    public int MaxHealth { get; } = 100;
    public int Health { get; private set; } = 100;

    internal void TakeDamage(int amount) => Health = Math.Max(0, Health - amount);
    internal void Heal(int amount) => Health = Math.Min(MaxHealth, Health + amount);
}
