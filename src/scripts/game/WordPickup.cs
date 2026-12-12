using Godot;

namespace WizardBattle.Game;

public partial class WordPickup : Node2D
{
    public string SpellId { get; private set; }
    public string SpellName { get; private set; }
    public string Word { get; private set; }
    public Vector2I CurPosition { get; private set; }
    public bool Collected { get; private set; }

    public void Setup(string spellId, string spellName, string word, Vector2I cell, TileMapLayer ground)
    {
        SpellId = spellId;
        SpellName = spellName;
        Word = word;
        CurPosition = cell;
        Position = ground.MapToLocal(cell);

        var label = new Label { Text = spellName };
        label.Position = new Vector2(-16, -8);
        AddChild(label);
    }

    public void Collect()
    {
        Collected = true;
        QueueFree();
    }
}