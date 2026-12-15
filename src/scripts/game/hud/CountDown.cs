using Godot;

public partial class CountDown : Control
{
    private Label _timeLabel;
    private ProgressBar _timeBar;

    public override void _Ready()
    {
        _timeLabel = GetNode<Label>("%TimeLabel");
        _timeBar = GetNode<ProgressBar>("%TimeBar");
    }

    public void SetTime(int seconds, int maximum)
    {
        _timeLabel.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        _timeBar.MaxValue = maximum;
        _timeBar.Value = seconds;
    }
}
