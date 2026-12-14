using Godot;

namespace WizardBattle.Game;

public partial class ArenaCamera : Camera2D
{
    private Vector2 _mapSize;
    private Vector2 _mapCenter;
    private bool _overview;

    public override void _Ready() => GetViewport().SizeChanged += FitMap;

    public override void _ExitTree() => GetViewport().SizeChanged -= FitMap;

    public void FocusPlayer(Vector2 position)
    {
        if (_overview) Zoom = Vector2.One * 2;
        _overview = false;
        GlobalPosition = position;
    }

    public void ShowOverview(TileMapLayer ground, Vector2I dimensions)
    {
        _mapSize = dimensions * ground.TileSet.TileSize;
        _mapCenter = ground.ToGlobal(_mapSize / 2);
        _overview = true;
        FitMap();
    }

    private void FitMap()
    {
        if (!_overview) return;

        Vector2 size = GetViewportRect().Size;
        if (size.X <= 0 || size.Y <= 0) return;
        GlobalPosition = _mapCenter;
        Zoom = Vector2.One * Mathf.Min(size.X / _mapSize.X, size.Y / _mapSize.Y) * 0.9f;
    }

    public void ZoomBy(float factor)
    {
        _overview = false;
        Zoom = Vector2.One * Mathf.Clamp(Zoom.X * factor, 0.1f, 4f);
    }

    public void Pan(Vector2 delta)
    {
        _overview = false;
        GlobalPosition -= delta / Zoom;
    }
}
