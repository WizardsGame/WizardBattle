using System;
using Godot;

namespace WizardBattle.Game;

public partial class ChallengePopup : CanvasLayer
{
    public event Action<string> Submitted;   // введённая форма
    public event Action Cancelled;

    private Label _challengeLabel;
    private LineEdit _answerInput;
    private Button _submitButton;
    private Button _cancelButton;

    public override void _Ready()
    {
        _challengeLabel = GetNode<Label>("%ChallengeLabel");
        _answerInput = GetNode<LineEdit>("%AnswerInput");
        _submitButton = GetNode<Button>("%SubmitButton");
        _cancelButton = GetNode<Button>("%CancelButton");

        _submitButton.Pressed += OnSubmit;
        _cancelButton.Pressed += OnCancel;
        _answerInput.TextSubmitted += _ => OnSubmit();

        Hide();
    }

    public void ShowChallenge(string maskedSentence)
    {
        _challengeLabel.Text = maskedSentence;
        _answerInput.Text = string.Empty;
        Show();
        _answerInput.GrabFocus();
    }

    public void HideChallenge()
    {
        Hide();
        _answerInput.ReleaseFocus();
    }

    private void OnSubmit()
    {
        var text = _answerInput.Text?.Trim() ?? string.Empty;
        if (text.Length == 0) return;

        HideChallenge();
        Submitted?.Invoke(text);
    }

    private void OnCancel()
    {
        HideChallenge();
        Cancelled?.Invoke();
    }
}
