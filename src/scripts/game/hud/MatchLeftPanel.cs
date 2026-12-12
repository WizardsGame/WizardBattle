using System;
using Godot;
using System.Collections.Generic;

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
    private string _selectedWord;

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
        _spellButton.Pressed += OnSpellButtonPressed;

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

    public event Action<string, string> InventoryWordSelected;   // spellId, spellName
    private readonly Dictionary<string, string> _spellIdByText = new(StringComparer.Ordinal);

    public void ClearInventory()
    {
        _inventoryButtonGroup = new ButtonGroup();
        _inventoryButtonGroup.AllowUnpress = false;

        if (_inventoryList == null) return;

        foreach (Node child in _inventoryList.GetChildren())
            child.QueueFree();
    }

    public void SetWords(IEnumerable<(string SpellId, string SpellName)> words)
    {
        ClearInventory();
        _spellIdByText.Clear();
        foreach (var (spellId, spellName) in words)
        {
            _spellIdByText[spellName] = spellId;
            AddWord(spellName);
        }
    }

    private void OnInventoryWordPressed(string word)
    {
        _selectedWord = word;
        GD.Print($"выбрано слово {word}");
    }

    private void OnSpellButtonPressed()
    {
        if (string.IsNullOrWhiteSpace(_selectedWord))
        {
            GD.Print("Сначала выберите слово в инвентаре.");
            return;
        }

        _modalLayer.ShowModal(_selectedWord);
    }
}
