using System;
using Godot;
using System.Collections.Generic;
using WizardBattle.Game;
using WizardBattle.Session;

public partial class LobbySpells : CanvasLayer
{
    [Export] public string BackScenePath = "res://src/scenes/lobby/lobby.tscn";
    [Export] public string ContinueScenePath = "res://src/scenes/lobby/lobby_waiting.tscn";
    [Export] public PackedScene SpellItemScene { get; set; }
    [Export] public SpellRegistry Registry { get; set; }

    private List<(string Id, string Name)> _availableSpells = new();
    private readonly Dictionary<string, string> _selectedSpells = new(StringComparer.Ordinal);
    private GameSession _session;
    private Button _continueButton;
    private int _sentenceCount;

    public override void _Ready()
    {
        _session = GetNode<GameSession>("/root/GameSession");
        _continueButton = GetNode<Button>("%ContinueButton");
        _continueButton.Pressed += OnContinueButtonPressed;
        GetNode<Button>("%BackButton").Pressed += OnBackButtonPressed;

        if (Registry == null)
        {
            GD.PrintErr("LobbySpells: Registry не назначен в инспекторе!");
            UpdateContinueButton();
            return;
        }

        Registry.Build();
        if (Registry.All == null || Registry.All.Count == 0)
        {
            GD.PrintErr("LobbySpells: Registry пуст — добавь заклинания в SpellRegistry.Spells!");
            UpdateContinueButton();
            return;
        }

        foreach (var (id, spell) in Registry.All)
            _availableSpells.Add((id, spell.SpellName));

        var items = GetNode<VBoxContainer>("%SpellItemsVBox");
        var draft = _session.Draft;
        if (draft != null)
        {
            foreach (var sentencesList in draft.SentencesByWord.Values)
            {
                foreach (var sentence in sentencesList)
                {
                    int selectedIndex = -1;
                    if (draft.SpellIdBySentence.TryGetValue(sentence, out var spellId))
                    {
                        selectedIndex = _availableSpells.FindIndex(spell => spell.Id == spellId);
                        if (selectedIndex >= 0)
                            _selectedSpells.Add(sentence, spellId);
                    }

                    var item = SpellItemScene.Instantiate<LobbySpellItem>();
                    item.Setup(sentence, _availableSpells, selectedIndex);
                    item.SpellSelected += selectedId => OnSpellSelected(sentence, selectedId);
                    items.AddChild(item);
                    _sentenceCount++;
                }
            }
        }

        UpdateContinueButton();
    }

    private void OnSpellSelected(string sentence, string spellId)
    {
        _selectedSpells[sentence] = spellId;
        UpdateContinueButton();
    }

    private void UpdateContinueButton()
    {
        _continueButton.Disabled = _sentenceCount == 0 || _selectedSpells.Count != _sentenceCount;
    }

    private void OnBackButtonPressed()
    {
        SaveAssignments();
        ChangeScene(BackScenePath);
    }

    private void OnContinueButtonPressed()
    {
        if (_continueButton.Disabled) return;

        GD.Print($"[LobbySpells] _selectedSpells: {_selectedSpells.Count}");
        foreach (var (s, id) in _selectedSpells)
            GD.Print($"  \"{s}\" → {id}");

        SaveAssignments();
        ChangeScene(ContinueScenePath);
    }

    private void SaveAssignments()
    {
        if (_session.Draft is { } draft)
            draft.SpellIdBySentence = new Dictionary<string, string>(_selectedSpells, StringComparer.Ordinal);
    }

    private bool ChangeScene(string path)
    {
        var error = GetTree().ChangeSceneToFile(path);
        if (error == Error.Ok) return true;

        GD.PushError($"Не удалось открыть сцену {path}: {error}");
        return false;
    }
}
