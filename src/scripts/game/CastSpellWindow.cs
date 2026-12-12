using System;
using System.Collections.Generic;
using Godot;
using WizardBattle.Game;
using WizardBattle.Lessons;

public partial class CastSpellWindow : PanelContainer
{
    public event Action<string, string> Submitted;
    public event Action Cancelled;

    private CountDown _countDown;
    private Label _wordLabel;
    private VBoxContainer _choiceList;
    private MarginContainer _answerScreen;
    private Button _backButton;
    private Button _speakButton;
    private HFlowContainer _sentenceFlow;
    private readonly List<LineEdit> _answerInputs = new();
    private IReadOnlyList<ChallengeView> _challenges;
    private int _selectedIndex = -1;

    public override void _Ready()
    {
        _countDown = GetNode<CountDown>("%CountDown");
        _wordLabel = GetNode<Label>("%TitleLabel");
        _choiceList = GetNode<VBoxContainer>("%ChoiceList");
        _answerScreen = GetNode<MarginContainer>("%AnswerScreen");
        _backButton = GetNode<Button>("%BackToChoicesButton");
        _speakButton = GetNode<Button>("%SpeakButton");
        _sentenceFlow = GetNode<HFlowContainer>("%SentenceFlow");
        _countDown.Expired += () => Cancelled?.Invoke();
        GetNode<Button>("%CancelButton").Pressed += () => Cancelled?.Invoke();
        _backButton.Pressed += ShowChoices;
        _speakButton.Pressed += Submit;
    }

    public void ShowChallenges(IReadOnlyList<ChallengeView> challenges, int durationSeconds)
    {
        _challenges = challenges;
        _wordLabel.Text = $"Слово: {challenges[0].Word}";
        _selectedIndex = -1;
        _answerInputs.Clear();
        ClearChildren(_sentenceFlow);
        ClearChildren(_choiceList);
        for (int i = 0; i < challenges.Count; i++)
        {
            int index = i;
            var button = new Button
            {
                Text = challenges[i].MaskedSentence.Replace(SentenceMarkup.BlankMarker, "____"),
                Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 50)
            };
            button.AddThemeFontSizeOverride("font_size", 20);
            button.Pressed += () => SelectChallenge(index);
            _choiceList.AddChild(button);
        }

        ShowChoices();

        _countDown.DurationSeconds = durationSeconds;
        _countDown.StartCountdown();
    }

    public void StopCountdown() => _countDown.StopCountdown();

    private void ShowChoices()
    {
        _answerScreen.Hide();
        _speakButton.Hide();
        _backButton.Hide();
        _choiceList.Show();
        _choiceList.GetChild<Button>(Math.Max(0, _selectedIndex)).GrabFocus();
    }

    private void SelectChallenge(int index)
    {
        _choiceList.Hide();
        _answerScreen.Show();
        _backButton.Show();
        _speakButton.Show();

        if (_selectedIndex != index)
        {
            _selectedIndex = index;
            BuildSentence(index);
        }

        UpdateSpeakButton();
        if (_answerInputs.Count > 0) _answerInputs[0].GrabFocus();
    }

    private void BuildSentence(int index)
    {
        _answerInputs.Clear();
        ClearChildren(_sentenceFlow);

        string[] segments = _challenges[index].MaskedSentence.Split(SentenceMarkup.BlankMarker, StringSplitOptions.None);
        for (int i = 0; i < segments.Length; i++)
        {
            if (i > 0) AddAnswerInput();
            foreach (var word in segments[i].Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                var label = new Label { Text = word, VerticalAlignment = VerticalAlignment.Center };
                label.AddThemeFontSizeOverride("font_size", 22);
                _sentenceFlow.AddChild(label);
            }
        }
    }

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void AddAnswerInput()
    {
        var input = new LineEdit
        {
            CustomMinimumSize = new Vector2(115, 36),
            PlaceholderText = "…",
            Alignment = HorizontalAlignment.Center,
            KeepEditingOnTextSubmit = true
        };
        input.AddThemeFontSizeOverride("font_size", 22);
        input.TextChanged += _ => UpdateSpeakButton();
        input.TextSubmitted += _ => Submit();
        _answerInputs.Add(input);
        _sentenceFlow.AddChild(input);
    }

    private void UpdateSpeakButton() => _speakButton.Disabled = !TryGetSubmission(out _);

    private bool TryGetSubmission(out string sentence) => SentenceMarkup.TryFill(
        _challenges[_selectedIndex].MaskedSentence,
        _answerInputs.ConvertAll(input => input.Text),
        out sentence);

    private void Submit()
    {
        if (!_answerScreen.IsVisibleInTree()) return;

        if (TryGetSubmission(out var sentence))
        {
            Submitted?.Invoke(_challenges[_selectedIndex].ChallengeId, sentence);
            return;
        }

        _answerInputs.Find(input => string.IsNullOrWhiteSpace(input.Text) || input.Text.Contains('#'))?.GrabFocus();
    }
}
