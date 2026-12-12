// Wizard.cs
using Godot;
using System;
using System.Collections.Generic;

namespace WizardBattle.Game;

public partial class Wizard : Node2D
{
    [Export] public int speedTile { get; set; } = 5;
    [Export] public int Health { get; set; } = 100;
    [Export] public int MaxHealth { get; set; } = 100;

    private Vector2I _posInCells;
    public Vector2I CurPosition => _posInCells;

    public void PlaceOnCell(Vector2I targetCell, TileMapLayer groundLayer)
    {
        _posInCells = targetCell;
        Position = groundLayer.MapToLocal(targetCell);
        GD.Print($"Position {CurPosition.X}, {CurPosition.Y}");
    }

    public void TakeDamage(int amount)
    {
        Health = Mathf.Max(0, Health - amount);
        GD.Print($"{Name} получает {amount} урона. HP: {Health}/{MaxHealth}");
    }

    public void Heal(int amount)
    {
        Health = Mathf.Min(Health + amount, MaxHealth);
        GD.Print($"{Name} лечит {amount} здоровья. HP: {Health}/{MaxHealth}");
    }
}