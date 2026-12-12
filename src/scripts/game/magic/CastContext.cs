using System;
using Godot;
using WizardBattle.Maps;

namespace WizardBattle.Game;

public sealed class CastContext
{
    public Wizard Caster { get; init; }
    public Vector2I TargetCell { get; init; }
    public Wizard TargetWizard { get; init; }
    public MapData Map { get; init; }
    public TileMapLayer Ground { get; init; }
    public Func<Vector2I, Wizard> FindWizardAt { get; init; }

    public VirtualCell CellAt(Vector2I c) => Map.Cells[c.X, c.Y];
    public bool InBounds(Vector2I c) =>
        c.X >= 0 && c.Y >= 0 && c.X < Map.Width && c.Y < Map.Height;

    public CastContext WithTarget(Vector2I cell, Wizard target) => new()
    {
        Caster = Caster,
        TargetCell = cell,
        TargetWizard = target,
        Map = Map,
        Ground = Ground,
        FindWizardAt = FindWizardAt
    };
}
