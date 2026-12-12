using System;
using Godot;

namespace WizardBattle.Maps;

/// <summary>Хранит идентификатор карты и прямоугольную сетку её клеток.</summary>
public class MapData
{
    public string Id { get; }

    public VirtualCell[,] Cells { get; }

    public int Width => Cells.GetLength(0);
    public int Height => Cells.GetLength(1);

    /// <summary>Создаёт карту из заполненной сетки.</summary>
    /// <param name="id">Идентификатор карты.</param>
    /// <param name="cells">Клетки карты по координатам X и Y.</param>
    public MapData(string id, VirtualCell[,] cells)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(cells);

        if (cells.GetLength(0) == 0 || cells.GetLength(1) == 0)
            throw new ArgumentException("Карта не может быть пустой.", nameof(cells));

        foreach (var cell in cells)
        {
            if (cell is null)
                throw new ArgumentException("Все клетки карты должны быть заполнены.", nameof(cells));
        }

        Id = id;
        Cells = cells;
    }

    public bool IsWithinBoundary(Vector2I curPosInCells)
    {
        return curPosInCells.X >= 0 && curPosInCells.Y >= 0 
        && curPosInCells.X < Width && curPosInCells.Y < Height;
    }
}
