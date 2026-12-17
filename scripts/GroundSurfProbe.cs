using Godot;

namespace OpenWorldSeries;

/// <summary>--owsgroundsurf: name the surface actually drawn under his feet by casting a ray at the meshes, then give
/// only that surface the ground finish, so the water and everything else that shares the node keeps its own material.
/// </summary>
public partial class GroundSurfProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private CityTiles _city;
    private bool _applied;

    public override void _Process(double delta)
    {
        _f++;
        _city ??= Game?.GetNodeOrNull<CityTiles>("World/City");
        if (_city == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 12)
        {
            var p = Game.PlayerNode.Position;
            var from = new Vector3(p.X, p.Y + 40f, p.Z);
            var report = _city.GroundHit(from, Vector3.Down, 200f, out var piece, out var surface, out var hit);
            int pieceIndex = _city.LastHitPiece;
            GD.Print($"OWSGROUNDSURF under feet: {report}");
            // a few more points around him, so the answer is not a one-off
            foreach (var off in new[] { new Vector2(0f, 6f), new Vector2(6f, 0f), new Vector2(0f, -6f), new Vector2(-6f, 0f),
                                        new Vector2(0f, 20f), new Vector2(20f, 0f), new Vector2(0f, -20f), new Vector2(-20f, 0f),
                                        new Vector2(3f, 3f), new Vector2(-3f, -3f) })
            {
                var q = new Vector3(p.X + off.X, p.Y + 40f, p.Z + off.Y);
                GD.Print($"OWSGROUNDSURF at ({q.X:F0},{q.Z:F0}): " +
                         _city.GroundHit(q, Vector3.Down, 200f, out _, out _, out _));
            }
            // what surfaces does the piece under his feet actually carry?
            var terr = Game.GetNodeOrNull<CityTiles>("World/City");
            if (terr != null)
                foreach (var name in new[] { "Town_Ground", "Terrain", "Roads" })
                    GD.Print($"OWSGROUNDSURF surfaces {name}: {terr.SurfaceReport(name, p)}");
            if (surface >= 0)
            {
                GD.Print($"OWSGROUNDSURF apply: {_city.ApplyGroundToSurface(pieceIndex, surface, false, 0.60f, 0.40f)}");
                _applied = true;
            }
            return;
        }
        if (_f == 40 && _applied)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-shops-ground-surface.png");
            GD.Print("OWSGROUNDSURF saved /downloads/city-shops-ground-surface.png");
        }
        if (_f == 60) GetTree().Quit();
    }
}
