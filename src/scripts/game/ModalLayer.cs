using Godot;

public partial class ModalLayer : Control
{
    [Export] private CastSpellWindow _castSpellWindow;

    public override void _Ready()
    {
        Visible = false;
        _castSpellWindow.TimeExpired += HideModal;
        _castSpellWindow.SpeakRequested += HideModal;
    }

    public void ShowModal(string selectedWord)
    {
        _castSpellWindow.SetSelectedWord(selectedWord);
        Visible = true;
        _castSpellWindow.StartCountdown();
    }

    public void HideModal()
    {
        if (!Visible)
            return;

        GD.Print($"Выбранное слово: {_castSpellWindow.SelectedWord}");
        GD.Print($"Введённые ответы: {string.Join(", ", _castSpellWindow.EnteredWords)}");
        _castSpellWindow.StopCountdown();
        Visible = false;
    }
}