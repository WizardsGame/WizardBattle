using System;
using Godot;

namespace WizardBattle.Game;

public partial class MatchLeftPanel : PanelContainer
{
    [Export] private PackedScene _inventoryWordScene;
    private VBoxContainer _inventoryList;
    private ProgressBar _healthBar;
    private Label _healthText;
    private ModalLayer _modalLayer;
    private ButtonGroup _inventoryButtonGroup = new();

    private Button _movementButton;
    private Button _spellButton;

    public override void _Ready()
    {
        _inventoryButtonGroup.AllowUnpress = false;
        _inventoryList = GetNode<VBoxContainer>("%InventoryList");
        _healthBar = GetNode<ProgressBar>("%HealthBar");
        _healthText = GetNode<Label>("%HealthText");
        _modalLayer = GetNode<ModalLayer>("../../../ModalLayer");
        _movementButton = GetNode<Button>("%MovementButton");
        _spellButton = GetNode<Button>("%SpellButton");


        //_movementButton.Pressed += () => MovementRequested?.Invoke();
        _spellButton.Pressed += () => _modalLayer.Visible = true;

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
        inventoryWord.ToggleMode = true;
        inventoryWord.ButtonGroup = _inventoryButtonGroup;
        inventoryWord.WordPressed += OnInventoryWordPressed;
        _inventoryList.AddChild(inventoryWord);
        return inventoryWord;
    }

    public void ClearInventory()
    {
        _inventoryButtonGroup = new ButtonGroup();
        _inventoryButtonGroup.AllowUnpress = false;
        foreach (Node child in _inventoryList.GetChildren())
            child.QueueFree();
    }

    private void OnInventoryWordPressed(string word)
    {
        GD.Print($"выбрано слово {word}");
    }
}
