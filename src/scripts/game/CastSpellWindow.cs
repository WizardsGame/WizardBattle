using Godot;
using System;

public partial class CastSpellWindow : PanelContainer
{
	[Export] public Button CloseButton { get; private set; }
	public override void _Ready()
	{
		CloseButton = GetNode<Button>("%CloseButton");
	}
}
