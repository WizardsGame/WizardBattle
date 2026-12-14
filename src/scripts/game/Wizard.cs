using Godot;

namespace WizardBattle.Game;

public partial class Wizard : Node2D
{
    public void Render(WizardSnapshot state, TileMapLayer ground, bool showName)
    {
        GetNode<Label>("NameLabel").Text = showName ? state.Name : string.Empty;
        GlobalPosition = ground.ToGlobal(ground.MapToLocal(state.CurPosition));
    }
}
