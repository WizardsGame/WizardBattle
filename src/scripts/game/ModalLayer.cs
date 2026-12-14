using System;
using Godot;
using WizardBattle.Game;

public partial class ModalLayer : Control
{
    [Export] private CastSpellWindow _castSpellWindow;

    public event Action<string, string, bool> AnswerChanged;

    public override void _Ready()
    {
        Hide();
        _castSpellWindow.AnswerChanged += (id, sentence, submit) => AnswerChanged?.Invoke(id, sentence, submit);
    }

    public void ShowModal(string word, SpellOption option)
    {
        Show();
        _castSpellWindow.ShowChallenge(word, option);
    }

    public void SetTime(int seconds, int maximum) => _castSpellWindow.SetTime(seconds, maximum);
}
