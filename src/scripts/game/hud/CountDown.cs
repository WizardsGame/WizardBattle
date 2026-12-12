using Godot;
using System;

public partial class CountDown : Control
{
	[Signal]
	public delegate void ExpiredEventHandler();

	[Export]
	public int DurationSeconds { get; set; } = 60;

	private Label _timeLabel;
	private ProgressBar _timeBar;
	private Timer _tickTimer;
	private int _remainingSeconds;

	public override void _Ready()
	{
		_timeLabel = GetNode<Label>("%TimeLabel");
		_timeBar = GetNode<ProgressBar>("%TimeBar");
		_tickTimer = GetNode<Timer>("TickTimer");
		_tickTimer.Timeout += OnTick;
		UpdateDisplay();
	}

	public void StartCountdown()
	{
		_remainingSeconds = Math.Max(0, DurationSeconds);
		_timeBar.MaxValue = Math.Max(1, DurationSeconds);
		UpdateDisplay();

		if (_remainingSeconds == 0)
		{
			EmitSignal(SignalName.Expired);
			return;
		}

		_tickTimer.Start();
	}

	public void StopCountdown()
	{
		_tickTimer.Stop();
	}

	private void OnTick()
	{
		_remainingSeconds = Math.Max(0, _remainingSeconds - 1);
		UpdateDisplay();

		if (_remainingSeconds == 0)
		{
			_tickTimer.Stop();
			EmitSignal(SignalName.Expired);
		}
	}

	private void UpdateDisplay()
	{
		_timeLabel.Text = $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";
		_timeBar.Value = _remainingSeconds;
	}
}
