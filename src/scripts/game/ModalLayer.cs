using System;
using Godot;
using WizardBattle.Game;

public partial class ModalLayer : Control
{
    [Export] private CastSpellWindow _castSpellWindow;

    public event Action<string, string> Submitted;

    public override void _Ready()
    {
        Hide();
        _castSpellWindow.Submitted += (id, sentence) => Submitted?.Invoke(id, sentence);
    }

    public void ShowModal(string word, SpellOption option, int durationSeconds)
    {
        Show();
        _castSpellWindow.ShowChallenge(word, option, durationSeconds);
    }

    public void HideModal()
    {
        if (!Visible) return;

        _castSpellWindow.StopCountdown();
        Hide();
    }
}
