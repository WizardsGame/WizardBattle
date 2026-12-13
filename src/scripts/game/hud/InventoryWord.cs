using System;
using Godot;

namespace WizardBattle.Game;

public partial class InventoryWord : VBoxContainer
{
    public event Action<string, SpellOption> OptionSelected;
    public event Action Collapsed;

    public void Setup(InventoryWordData data, SpellRegistry registry, ButtonGroup words, ButtonGroup spells, bool canCast)
    {
        var header = GetNode<Button>("%WordButton");
        var options = GetNode<VBoxContainer>("%Options");
        header.ButtonGroup = words;
        header.Text = $"▶ {data.Word}";
        header.Toggled += expanded =>
        {
            header.Text = $"{(expanded ? "▼" : "▶")} {data.Word}";
            options.Visible = expanded;
            if (!expanded) Collapsed?.Invoke();
        };

        // Нумерация различает варианты с одинаковым заклинанием.
        foreach (var option in data.Options)
        {
            var button = new Button
            {
                Text = $"{options.GetChildCount() + 1}. {registry.Get(option.SpellId).SpellName}",
                Disabled = !canCast,
                ToggleMode = true,
                ButtonGroup = spells,
                Alignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(0, 36)
            };
            button.AddThemeColorOverride("font_pressed_color", new Color("90d5ff"));
            button.Pressed += () => OptionSelected?.Invoke(data.Word, option);
            options.AddChild(button);
        }
    }
}
