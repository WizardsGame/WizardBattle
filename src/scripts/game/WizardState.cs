using System;
using Godot;

namespace WizardBattle.Game;

public enum EliminationReason
{
    Death,
    Disconnected
}

// Состояние мага в клетках карты, независимо от его узла в сцене.
public sealed class WizardState(string name, Vector2I position, int speed)
{
    public string Name { get; } = name;
    public Vector2I CurPosition { get; internal set; } = position;
    public int Speed { get; } = speed;
    public int MaxHealth { get; } = 100;
    public int Health { get; private set; } = 100;
    public bool IsAlive => Health > 0;
    public int? EliminationOrder { get; private set; }
    public EliminationReason? EliminationReason { get; private set; }

    internal void TakeDamage(int amount)
    {
        if (amount > 0) Health = Math.Max(0, Health - amount);
    }

    internal void Heal(int amount)
    {
        if (IsAlive && amount > 0) Health += Math.Min(MaxHealth - Health, amount);
    }

    internal void Eliminate(int order, EliminationReason reason)
    {
        if (EliminationOrder != null) return;
        Health = 0;
        EliminationOrder = order;
        EliminationReason = reason;
    }
}
