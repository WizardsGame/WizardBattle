using Godot;

public partial class ModalLayer : Control
{
    [Export] private CastSpellWindow _castSpellWindow;

    public override void _Ready()
    {
        Visible = false;
        _castSpellWindow.CloseButton.Pressed += HideModal;
    }

    public void HideModal()
    {
        Visible = false;
    }
}