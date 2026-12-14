using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WizardBattle.Game;

public partial class MatchLeftPanel : PanelContainer
{
    [Export] private PackedScene _inventoryWordScene;
    private VBoxContainer _inventoryList;
    private ProgressBar _healthBar;
    private Label _healthText;
    private Label _turnStatus;
    private Label _turnClock;
    private Label _castStatus;
    private Button _spellButton;
    private Button _endTurnButton;
    private readonly ButtonGroup _spells = new();

    public event Action MovementRequested;
    public event Action<string, SpellOption> OptionSelected;
    public event Action SelectionCleared;
    public event Action SpellRequested;
    public event Action EndTurnRequested;

    public override void _Ready()
    {
        _inventoryList = GetNode<VBoxContainer>("%InventoryList");
        _healthBar = GetNode<ProgressBar>("%HealthBar");
        _healthText = GetNode<Label>("%HealthText");
        _turnStatus = GetNode<Label>("%TurnStatus");
        _turnClock = GetNode<Label>("%TurnClock");
        _castStatus = GetNode<Label>("%CastStatus");
        _spellButton = GetNode<Button>("%SpellButton");
        _spellButton.Disabled = true;
        GetNode<Button>("%MovementButton").Pressed += () => MovementRequested?.Invoke();
        _spellButton.Pressed += () => SpellRequested?.Invoke();
        _endTurnButton = GetNode<Button>("%EndTurnButton");
        _endTurnButton.Pressed += () => EndTurnRequested?.Invoke();
    }

    public void SetActionsEnabled(bool canMove, bool canCast, bool canEndTurn)
    {
        GetNode<Button>("%MovementButton").Disabled = !canMove;
        _endTurnButton.Disabled = !canEndTurn;
        if (!canCast) SetSpellEnabled(false);
        foreach (var button in _spells.GetButtons())
            button.Disabled = !canCast;
    }

    public void SetSpellEnabled(bool enabled) => _spellButton.Disabled = !enabled;

    public void ClearSelection()
    {
        if (_spells.GetPressedButton() is { } selected)
            selected.ButtonPressed = false;
        SetSpellEnabled(false);
    }

    public void SetTurn(MatchSnapshot snapshot, int localPlayerId)
    {
        _turnClock.Visible = snapshot.Turn.ActivePlayerId != null;
        if (snapshot.Result is { } result)
        {
            _turnStatus.Text = result.Reason switch
            {
                MatchEndReason.LastWizardStanding =>
                    $"Победитель — {snapshot.Wizards.Single(w => w.PlayerId == result.WinnerId).Name}",
                MatchEndReason.AllEliminated => "Ничья. Все маги выбыли.",
                MatchEndReason.RoundLimit => "Ничья. Достигнут лимит раундов.",
                MatchEndReason.AllDisconnected => "Все игроки отключились",
                _ => "Матч завершён"
            };
            return;
        }
        if (snapshot.Turn.Round == 0)
        {
            _turnStatus.Text = "Ожидаем готовности игроков…";
            return;
        }
        var active = snapshot.Wizards.SingleOrDefault(w => w.PlayerId == snapshot.Turn.ActivePlayerId);
        string status = active switch
        {
            null when snapshot.Wizards.All(w => !w.IsConnected) => "Все игроки отключились",
            null => "Ходы завершены",
            _ when active.PlayerId == localPlayerId => "Ваш ход",
            _ => $"Ходит {active.Name}"
        };
        _turnStatus.Text = $"Раунд {snapshot.Turn.Round} / {snapshot.Settings.MaxRound}\n{status}";
    }

    public void SetTime(int turn, int? write)
    {
        _turnClock.Text = write is int wrt
            ? $"Ход на паузе — {turn / 60:00}:{turn % 60:00}\nВвод — {wrt / 60:00}:{wrt % 60:00}"
            : $"Ход — {turn / 60:00}:{turn % 60:00}";
    }

    public void SetHealth(double current, double maximum)
    {
        _healthBar.MaxValue = Math.Max(1, maximum);
        _healthBar.Value = Math.Clamp(current, 0, _healthBar.MaxValue);
        _healthText.Text = $"{_healthBar.Value:0}/{_healthBar.MaxValue:0}";
    }

    public void SetCastStatus(string message) => _castStatus.Text = message;

    private void ClearList()
    {
        ClearSelection();
        foreach (var child in _inventoryList.GetChildren())
        {
            _inventoryList.RemoveChild(child);
            child.QueueFree();
        }
    }

    public void ShowPlayerControls()
    {
        ClearList();
        GetNode<Control>("%HealthCenter").Show();
        GetNode<Control>("%ActionButtons").Show();
        SetCastStatus(string.Empty);
    }

    public void ShowPlayers(IEnumerable<WizardSnapshot> players, bool eliminated)
    {
        GetNode<Control>("%HealthCenter").Hide();
        GetNode<Control>("%ActionButtons").Hide();
        ClearList();
        _inventoryList.AddChild(new Label { Text = "Игроки", HorizontalAlignment = HorizontalAlignment.Center });
        foreach (var wizard in players)
            _inventoryList.AddChild(new Label
            {
                Text = wizard switch
                {
                    { IsConnected: false } => $"{wizard.Name} — отключился",
                    { IsAlive: false } => $"{wizard.Name} — выбыл",
                    _ => $"{wizard.Name} — {wizard.Health}/{wizard.MaxHealth} HP"
                },
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            });
        SetCastStatus((eliminated ? "Вы выбыли. " : "") + "Перетаскивайте карту средней кнопкой мыши.");
    }

    public void SetWords(IEnumerable<InventoryWordData> words, SpellRegistry registry)
    {
        ClearList();
        var group = new ButtonGroup { AllowUnpress = true };
        foreach (var word in words)
        {
            var item = _inventoryWordScene.Instantiate<InventoryWord>();
            _inventoryList.AddChild(item);
            item.Setup(word, registry, group, _spells);
            item.OptionSelected += (key, option) => OptionSelected?.Invoke(key, option);
            item.Collapsed += () => SelectionCleared?.Invoke();
        }
    }
}
