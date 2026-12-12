using System;
using System.Collections.Generic;
using Godot;

namespace WizardBattle.Game;

public partial class MatchLeftPanel : PanelContainer
{
    [Export] private PackedScene _inventoryWordScene;
    private VBoxContainer _inventoryList;
    private ProgressBar _healthBar;
    private Label _healthText;
    private Label _castStatus;
    private Button _spellButton;
    private string _selectedWord;

    public event Action MovementRequested;
    public event Action<string> SpellRequested;

    public override void _Ready()
    {
        _inventoryList = GetNode<VBoxContainer>("%InventoryList");
        _healthBar = GetNode<ProgressBar>("%HealthBar");
        _healthText = GetNode<Label>("%HealthText");
        _castStatus = GetNode<Label>("%CastStatus");
        _spellButton = GetNode<Button>("%SpellButton");
        _spellButton.Disabled = true;
        GetNode<Button>("%MovementButton").Pressed += () => MovementRequested?.Invoke();
        _spellButton.Pressed += () =>
        {
            if (_selectedWord != null) SpellRequested?.Invoke(_selectedWord);
        };
    }

    public void SetHealth(double current, double maximum)
    {
        _healthBar.MaxValue = Math.Max(1, maximum);
        _healthBar.Value = Math.Clamp(current, 0, _healthBar.MaxValue);
        _healthText.Text = $"{_healthBar.Value:0}/{_healthBar.MaxValue:0}";
    }

    public void SetCastStatus(string message) => _castStatus.Text = message;

    public void SetWords(IEnumerable<string> words)
    {
        foreach (var child in _inventoryList.GetChildren())
        {
            _inventoryList.RemoveChild(child);
            child.QueueFree();
        }

        _selectedWord = null;
        _spellButton.Disabled = true;
        var group = new ButtonGroup();
        foreach (var word in words)
        {
            var item = _inventoryWordScene.Instantiate<InventoryWord>();
            item.SetWord(word);
            item.ToggleMode = true;
            item.ButtonGroup = group;
            item.WordPressed += selected =>
            {
                _selectedWord = selected;
                _spellButton.Disabled = false;
            };
            _inventoryList.AddChild(item);
        }
    }
}
