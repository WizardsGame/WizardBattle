using Godot;

namespace WizardBattle.Game;

public partial class Wizard : Node2D
{
    public void Render(WizardSnapshot state, TileMapLayer ground, bool showName)
    {
        GetNode<Label>("NameLabel").Text = showName ? state.Name : string.Empty;
        Modulate = state.IsConnected ? Colors.White : new Color(1, 1, 1, 0.45f);
        GlobalPosition = ground.ToGlobal(ground.MapToLocal(state.CurPosition));
    }
}
