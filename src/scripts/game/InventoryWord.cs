using System;
using Godot;

namespace WizardBattle.Game;

public partial class InventoryWord : Button
{
    public event Action<string> WordPressed;

    public string Word => Text;

    public override void _Ready()
    {
        Alignment = HorizontalAlignment.Center;
        Pressed += OnPressed;
    }

    public void SetWord(string word)
    {
        Text = word ?? string.Empty;
    }

    private void OnPressed()
    {
        WordPressed?.Invoke(Word);
    }
}
