using Godot;

namespace OpenWorldSeries;

/// <summary>--owspave: stand on the pavement at eye height, look along it so it fills the lower third and runs away,
/// with the kerb, the road and a shopfront step in shot, and take the same frame twice - finish off, finish on. Then
/// report which piece and surface the ray under the camera actually lands on, so the frame and the claim match.
/// </summary>
public partial class GroundSurfProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private CityTiles _city;
    private string _piece = "none";
    private int _surface = -1, _pieceIndex = -1;

    public override void _Process(double delta)
    {
        _f++;
        _city ??= Game?.GetNodeOrNull<CityTiles>("World/City");
        if (_city == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 12)
        {
            var shops = Game.GetNodeOrNull<CityShops>("CityShops");
            var p = Game.PlayerNode.Position;
            Vector3 front = default, face = default, along = default;
            float best = 1e9f;
            if (shops != null)
                foreach (var of in shops.OpenFronts)
                {
                    float d = new Vector2(of.pos.X - p.X, of.pos.Z - p.Z).Length();
                    if (d < best) { best = d; front = of.pos; face = of.face; along = of.along; }
                }
            // on the pavement in front of the shop, looking along the pavement rather than at the wall
            var stand = front + face * 1.1f;
            stand.Y = MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight;
            var pl = Game.PlayerNode;
            pl.Position = stand;
            var dir = new Vector3(along.X, 0f, along.Z).Normalized();
            pl.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
            pl.Pitch = -0.13f;
            pl.MoveX = 0f;
            pl.MoveY = 0f;
            var report = _city.GroundHit(new Vector3(stand.X, stand.Y + 6f, stand.Z), Vector3.Down, 60f,
                                        out _piece, out _surface, out var hit);
            _pieceIndex = _city.LastHitPiece;
            GD.Print($"OWSPAVE stand=({stand.X:F1},{stand.Y:F2},{stand.Z:F1}) along=({dir.X:F2},{dir.Z:F2}) " +
                     $"shopfront=({front.X:F1},{front.Z:F1}) under camera: {report} pieceIndex={_pieceIndex} " +
                     $"finished={_city.IsGroundFinished(_pieceIndex, _surface)}");
            _city.ClearGroundMaterial();
            return;
        }
        if (_f == 26)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-shops-pave-plain.png");
            GD.Print("OWSPAVE saved plain");
            _city.ApplyGroundMaterial(false, 0.75f, 0.55f);
            return;
        }
        if (_f == 44)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-shops-pave-finish.png");
            GD.Print("OWSPAVE saved finish");
            GD.Print($"OWSPAVE under camera now: finished={_city.IsGroundFinished(_pieceIndex, _surface)}");
        }
        if (_f == 50)
        {
            // the teal floor is neither Town_Ground nor Terrain: hide Roads and the street goes away entirely
            _city.SetNameVisible("Roads", false);
        }
        if (_f == 56) { using var im0 = Game.GetViewport().GetTexture().GetImage(); im0.SavePng("/downloads/city-shops-pave-no-roads.png"); GD.Print("OWSPAVE saved no-roads"); }
        if (_f == 60)
        {
            _city.SetNameVisible("Roads", true);
            _city.ApplyGroundMaterial(true, 0.62f, 0.34f);
        }
        if (_f == 70) { using var im1 = Game.GetViewport().GetTexture().GetImage(); im1.SavePng("/downloads/city-shops-road-finish.png"); GD.Print("OWSPAVE saved road-finish"); }
        if (_f == 76) GetTree().Quit();

    }
}
