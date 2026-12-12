using System;
using System.Collections.Generic;
using Godot;
using WizardBattle.Game;

public partial class ModalLayer : Control
{
    [Export] private CastSpellWindow _castSpellWindow;

    public event Action<string, string> Submitted;
    public event Action Cancelled;

    public override void _Ready()
    {
        Hide();
        _castSpellWindow.Submitted += (id, sentence) => Submitted?.Invoke(id, sentence);
        _castSpellWindow.Cancelled += () => Cancelled?.Invoke();
    }

    public void ShowModal(IReadOnlyList<ChallengeView> challenges, int durationSeconds)
    {
        Show();
        _castSpellWindow.ShowChallenges(challenges, durationSeconds);
    }

    public void HideModal()
    {
        if (!Visible) return;

        _castSpellWindow.StopCountdown();
        Hide();
    }
}
