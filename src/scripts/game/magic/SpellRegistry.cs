using Godot;
using System.Collections.Generic;

namespace WizardBattle.Game;

[GlobalClass]
public partial class SpellRegistry : Resource
{
    [Export] public Godot.Collections.Array Spells { get; set; } = new();
    [Export] public Godot.Collections.Array Punishments { get; set; } = new();
    private Dictionary<string, Magic> _byId;
    private Dictionary<string, Magic> _punishmentsById;

    public void Build()
    {
        _byId = new Dictionary<string, Magic>();
        _punishmentsById = new Dictionary<string, Magic>();

        BuildInto(Spells, _byId, "spell");
        BuildInto(Punishments, _punishmentsById, "punishment");
    }

    private static void BuildInto(Godot.Collections.Array source, Dictionary<string, Magic> target, string kind)
    {
        if (source == null)
        {
            GD.PushError($"SpellRegistry: список {kind} равен null.");
            return;
        }

        foreach (var variant in source)
        {
            var obj = variant.As<GodotObject>();
            if (obj is not Magic m)
            {
                GD.PushError($"SpellRegistry: элемент в {kind} не является Magic.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(m.Id))
            {
                GD.PushError($"SpellRegistry: пустой Id у {kind} \"{m.SpellName}\" — пропущен.");
                continue;
            }

            if (target.ContainsKey(m.Id))
            {
                GD.PushError($"SpellRegistry: дубликат Id \"{m.Id}\" в {kind} — пропущен.");
                continue;
            }

            target[m.Id] = m;
        }
    }

    public Magic Get(string id) =>
        _byId != null && !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var m) ? m : null;

    public Magic GetPunishment(string id) =>
        _punishmentsById != null && !string.IsNullOrEmpty(id) &&
        _punishmentsById.TryGetValue(id, out var m) ? m : null;

    public Magic RandomPunishment()
    {
        if (_punishmentsById == null || _punishmentsById.Count == 0)
        {
            GD.PushError("SpellRegistry: список наказаний пуст.");
            return null;
        }

        var values = new List<Magic>(_punishmentsById.Values);
        return values[GD.RandRange(0, values.Count - 1)];
    }

    public IReadOnlyDictionary<string, Magic> All => _byId;
    public IReadOnlyDictionary<string, Magic> AllPunishments => _punishmentsById;
}
