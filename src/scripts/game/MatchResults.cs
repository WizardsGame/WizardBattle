using System.Linq;
using Godot;
using WizardBattle.Session;

namespace WizardBattle.Game;

public partial class MatchResults : CanvasLayer
{
    public override void _Ready()
    {
        var network = GetNode<MatchNetwork>("/root/MatchNetwork");
        var menu = GetNode<Button>("%MainMenu");
        menu.Pressed += () =>
        {
            menu.Disabled = true;
            if (network.FinalSnapshot == null)
                GetTree().ChangeSceneToFile("res://src/scenes/main/main.tscn");
            else
                network.LeaveMatch();
        };

        if (network.FinalSnapshot is not { } snapshot)
        {
            GetNode<Label>("%Outcome").Text = "Нет результатов матча";
            return;
        }

        ShowResults(snapshot, network.LocalPlayerId);
    }

    private void ShowResults(MatchSnapshot snapshot, int localPlayerId)
    {
        var result = snapshot.Result;
        var players = snapshot.Wizards.ToDictionary(w => w.PlayerId);
        GetNode<Label>("%Outcome").Text = result.Reason switch
        {
            MatchEndReason.LastWizardStanding => $"Победитель — {players[result.WinnerId.Value].Name}",
            MatchEndReason.AllDisconnected => "Все игроки отключились",
            _ => "Ничья"
        };
        GetNode<Label>("%Summary").Text = result.Reason switch
        {
            MatchEndReason.RoundLimit => "Достигнут лимит раундов. Места определены по оставшимся HP.",
            MatchEndReason.AllEliminated => "Все маги выбыли.",
            _ => $"Раунд {snapshot.Turn.Round} из {snapshot.Settings.MaxRound}"
        };

        var table = GetNode<Tree>("%Standings");
        table.SetColumnTitle(0, "Место");
        table.SetColumnTitle(1, "Игрок");
        table.SetColumnTitle(2, "Статус");
        table.SetColumnTitle(3, "HP");
        table.SetColumnTitleAlignment(1, HorizontalAlignment.Left);
        table.SetColumnExpand(0, false);
        table.SetColumnCustomMinimumWidth(0, 100);
        table.SetColumnExpand(2, false);
        table.SetColumnCustomMinimumWidth(2, 185);
        table.SetColumnExpand(3, false);
        table.SetColumnCustomMinimumWidth(3, 125);

        var root = table.CreateItem();
        foreach (var standing in result.Standings)
        {
            var wizard = players[standing.PlayerId];
            var row = table.CreateItem(root);
            bool local = wizard.PlayerId == localPlayerId;
            row.SetText(0, standing.Place.ToString());
            row.SetText(1, local ? $"{wizard.Name} (вы)" : wizard.Name);
            row.SetTooltipText(1, wizard.Name);
            row.SetText(2, wizard switch
            {
                { EliminationReason: EliminationReason.Disconnected } => "Отключился",
                { IsAlive: false } => "Выбыл",
                _ when wizard.PlayerId == result.WinnerId => "Победитель",
                _ => "В живых"
            });
            row.SetText(3, $"{wizard.Health}/{wizard.MaxHealth}");
            for (int column = 0; column < table.Columns; column++)
            {
                row.SetSelectable(column, false);
                if (column != 1) row.SetTextAlignment(column, HorizontalAlignment.Center);
                if (local) row.SetCustomBgColor(column, new Color("30485c"));
                if (wizard.PlayerId == result.WinnerId) row.SetCustomColor(column, new Color("ffde8c"));
            }
        }
    }
}
