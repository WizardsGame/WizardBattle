// SpellRegistry.cs
using Godot;
using System.Collections.Generic;

namespace WizardBattle.Game;

[GlobalClass]
public partial class SpellRegistry : Resource
{
	[Export] public Godot.Collections.Array<Magic> Spells { get; set; } = new();

	private Dictionary<string, Magic> _byId;

	public void Build()
	{
		_byId = new Dictionary<string, Magic>();
		foreach (var spell in Spells)
		{
			if (spell == null) continue;
			var id = spell.ResourcePath.GetFile().GetBaseName();
			_byId[id] = spell;
		}
	}

	public Magic Get(string id) =>
		_byId != null && _byId.TryGetValue(id, out var m) ? m : null;

	public IReadOnlyDictionary<string, Magic> All => _byId;
}
