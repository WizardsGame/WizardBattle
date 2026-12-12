using Godot;
using System;
using System.Collections.Generic;

public partial class CastSpellWindow : PanelContainer
{
	[Signal]
	public delegate void TimeExpiredEventHandler();

	public event Action SpeakRequested;

	private CountDown _countDown;
	private Button _speakButton;
	private HFlowContainer _sentenceFlow;
	private readonly List<LineEdit> _answerInputs = new();

	public string SelectedWord { get; private set; } = string.Empty;
	public IReadOnlyList<string> EnteredWords => _answerInputs.ConvertAll(input => input.Text.Trim());

	public override void _Ready()
	{
		_countDown = GetNode<CountDown>("%CountDown");
		_countDown.Expired += OnTimeExpired;
		_speakButton = GetNode<Button>("%SpeakButton");
		_speakButton.Pressed += OnSpeakPressed;
		_sentenceFlow = GetNode<HFlowContainer>("%SentenceFlow");
	}

	public void SetSelectedWord(string word)
	{
		SelectedWord = word?.Trim() ?? string.Empty;
		string sentence = GetSentenceForWord(SelectedWord);
		ClearSentenceElements();
		BuildSentenceElements(sentence);
	}

	private static string GetSentenceForWord(string selectedWord)
	{
		// TODO: запросить предложение у сервера, передав selectedWord.
		return "Here is blank #space1# and another blank #space2# and last blank #space3#.";
	}

	private void BuildSentenceElements(string sentence)
	{
		int position = 0;
		while (position < sentence.Length)
		{
			if (sentence[position] == '#')
			{
				int closingMarker = sentence.IndexOf('#', position + 1);
				if (closingMarker >= 0)
				{
					AddAnswerInput();
					position = closingMarker + 1;
					continue;
				}
			}

			if (char.IsWhiteSpace(sentence[position]))
			{
				position++;
				continue;
			}

			int tokenEnd = position;
			while (tokenEnd < sentence.Length && !char.IsWhiteSpace(sentence[tokenEnd]) && sentence[tokenEnd] != '#')
				tokenEnd++;

			if (tokenEnd == position)
			{
				position++;
				continue;
			}

			AddWordLabel(sentence[position..tokenEnd]);
			position = tokenEnd;
		}
	}

	private void AddWordLabel(string word)
	{
		var label = new Label
		{
			Text = word,
			VerticalAlignment = VerticalAlignment.Center
		};
		label.AddThemeFontSizeOverride("font_size", 30);
		_sentenceFlow.AddChild(label);
	}

	private void AddAnswerInput()
	{
		var input = new LineEdit
		{
			CustomMinimumSize = new Vector2(150, 44),
			PlaceholderText = "...",
			Alignment = HorizontalAlignment.Center
		};
		input.AddThemeFontSizeOverride("font_size", 30);
		_answerInputs.Add(input);
		_sentenceFlow.AddChild(input);
	}

	private void ClearSentenceElements()
	{
		_answerInputs.Clear();
		foreach (Node child in _sentenceFlow.GetChildren())
		{
			_sentenceFlow.RemoveChild(child);
			child.QueueFree();
		}
	}

	public void StartCountdown()
	{
		_countDown.StartCountdown();
	}

	public void StopCountdown()
	{
		_countDown.StopCountdown();
	}

	private void OnTimeExpired()
	{
		EmitSignal(SignalName.TimeExpired);
	}

	private void OnSpeakPressed()
	{
		SpeakRequested?.Invoke();
	}
}
