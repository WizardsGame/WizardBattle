using System;
using Godot;

namespace WizardBattle.Game;

public partial class MatchLeftPanel : PanelContainer
{
    private PackedScene _inventoryWordScene;
    private VBoxContainer _inventoryList;
    private ProgressBar _healthBar;
    private Label _healthText;

    public event Action<string> InventoryWordSelected;
    public event Action MovementRequested;
    public event Action SpellRequested;

    public override void _Ready()
    {
        _inventoryWordScene = GD.Load<PackedScene>("res://src/scenes/game/hud/inventory_word.tscn");
        _inventoryList = GetNode<VBoxContainer>("%InventoryList");
        _healthBar = GetNode<ProgressBar>("%HealthBar");
        _healthText = GetNode<Label>("%HealthText");

        GetNode<Button>("%MovementButton").Pressed += () => MovementRequested?.Invoke();
        GetNode<Button>("%SpellButton").Pressed += () => SpellRequested?.Invoke();

        for (int i = 1; i <= 20; i++)
            AddWord($"слово{i}");
    }

    public void SetHealth(double current, double maximum)
    {
        _healthBar.MaxValue = Math.Max(1, maximum);
        _healthBar.Value = Math.Clamp(current, 0, _healthBar.MaxValue);
        _healthText.Text = $"{_healthBar.Value:0}/{_healthBar.MaxValue:0}";
    }

    public InventoryWord AddWord(string word)
    {
        var inventoryWord = _inventoryWordScene.Instantiate<InventoryWord>();
        inventoryWord.SetWord(word);
        inventoryWord.WordPressed += OnInventoryWordPressed;
        _inventoryList.AddChild(inventoryWord);
        return inventoryWord;
    }

    public void ClearInventory()
    {
        foreach (Node child in _inventoryList.GetChildren())
            child.QueueFree();
    }

    private void OnInventoryWordPressed(string word)
    {
        InventoryWordSelected?.Invoke(word);
    }
}
