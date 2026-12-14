using System;
using System.Collections.Generic;
using Godot;
using WizardBattle.Game;
using WizardBattle.Lessons;

public partial class CastSpellWindow : PanelContainer
{
    public event Action<string, string, bool> AnswerChanged;

    private CountDown _countDown;
    private Label _wordLabel;
    private Button _speakButton;
    private HFlowContainer _sentenceFlow;
    private readonly List<LineEdit> _answerInputs = new();

    private SpellOption _option;
    private const ulong DraftIntervalMs = 100;
    private ulong _nextDraftAt;
    private string _lastDraft;
    private string _draft;
    private bool _lastSecond;

    public override void _Ready()
    {
        _countDown = GetNode<CountDown>("%CountDown");
        _wordLabel = GetNode<Label>("%TitleLabel");
        _speakButton = GetNode<Button>("%SpeakButton");
        _sentenceFlow = GetNode<HFlowContainer>("%SentenceFlow");
        _speakButton.Pressed += () => Submit();
    }

    public void ShowChallenge(string word, SpellOption option)
    {
        _option = option;
        _nextDraftAt = 0;
        _draft = _lastDraft = string.Empty;
        _lastSecond = false;
        _wordLabel.Text = $"Слово: {word}";
        BuildSentence();
        UpdateSpeakButton();
        if (_answerInputs.Count > 0) _answerInputs[0].GrabFocus();
    }

    public void SetTime(int seconds, int maximum)
    {
        _lastSecond = seconds <= 1;
        _countDown.SetTime(seconds, maximum);
    }

    public override void _Process(double delta)
    {
        if (_draft != _lastDraft && IsVisibleInTree()) FlushDraft();
    }

    private void FlushDraft()
    {
        if (_draft == _lastDraft) return;
        ulong now = Time.GetTicksMsec();
        // Очистку и последние правки перед тайм-аутом передаём без задержки.
        if (_draft.Length > 0 && !_lastSecond && now < _nextDraftAt) return;
        _nextDraftAt = now + DraftIntervalMs;
        _lastDraft = _draft;
        AnswerChanged?.Invoke(_option.ChallengeId, _draft, false);
    }

    private void BuildSentence()
    {
        _answerInputs.Clear();
        ClearChildren(_sentenceFlow);

        var segments = _option.MaskedSentence.Split(SentenceMarkup.BlankMarker, StringSplitOptions.None);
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
            MaxLength = SentenceMarkup.MaxSentenceLength,
            PlaceholderText = "…",
            Alignment = HorizontalAlignment.Center,
            KeepEditingOnTextSubmit = true
        };
        input.AddThemeFontSizeOverride("font_size", 22);
        input.TextChanged += _ =>
        {
            bool complete = TryGetSubmission(out var sentence);
            _speakButton.Disabled = !complete;
            // Очистка любого поля должна отменить и предыдущий полный ответ на хосте.
            _draft = sentence ?? string.Empty;
            FlushDraft();
        };
        input.TextSubmitted += _ => Submit();
        _answerInputs.Add(input);
        _sentenceFlow.AddChild(input);
    }

    private void UpdateSpeakButton() => _speakButton.Disabled = !TryGetSubmission(out _);

    private bool TryGetSubmission(out string sentence) => SentenceMarkup.TryFill(
        _option.MaskedSentence,
        _answerInputs.ConvertAll(input => input.Text),
        out sentence);

    private void Submit()
    {
        if (!IsVisibleInTree()) return;

        if (TryGetSubmission(out var sentence))
        {
            AnswerChanged?.Invoke(_option.ChallengeId, sentence, true);
            return;
        }

        _answerInputs.Find(input => string.IsNullOrWhiteSpace(input.Text) || input.Text.Contains('#'))?.GrabFocus();
    }
}
