using Godot;

namespace WizardBattle.Game;

public partial class WordPickup : Node2D
{
    public string Word { get; private set; }

    public void Setup(string word, Vector2I cell, TileMapLayer ground)
    {
        Word = word;
        GlobalPosition = ground.ToGlobal(ground.MapToLocal(cell));

        var label = new Label { Text = word, Position = new Vector2(-16, -8), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(label);
    }
}
