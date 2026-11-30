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

    // Заклинание-наказание за неверный ввод.
    [Export] public Magic Punishment { get; set; }

    // предложение (нормализованное) → заклинание
    private Dictionary<string, Magic> _sentenceToSpell = new(StringComparer.OrdinalIgnoreCase);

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

    public void SetSpellbook(Dictionary<string, Magic> sentenceToSpell)
    {
        _sentenceToSpell = sentenceToSpell ?? new(StringComparer.OrdinalIgnoreCase);
    }

    public Magic FindSpellBySentence(string sentence) =>
        _sentenceToSpell.TryGetValue(SpellText.Normalize(sentence), out var m) ? m : null;

    // Главная точка входа: точное совпадение → каст, иначе punishment.
    public bool CastSentence(string sentence, CastContext ctx)
    {
        var spell = FindSpellBySentence(sentence);
        if (spell != null)
        {
            spell.Cast(ctx);
            return true;
        }

        ApplyPunishment(ctx);
        return false;
    }

    private void ApplyPunishment(CastContext ctx)
    {
        if (Punishment == null)
        {
            GD.PrintErr("Punishment не задан в инспекторе Wizard!");
            return;
        }
        // Наказание бьёт кастера.
        Punishment.Cast(ctx.WithTarget(ctx.Caster.CurPosition, ctx.Caster));
    }
}