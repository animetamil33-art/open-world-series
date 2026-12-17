using Godot;

namespace OpenWorldSeries;

/// <summary>--owsview: stand where he stands, look down the street he opens on, wait for the traffic to move and save
/// the frame. Prints how far off the nearest street his stand is, so the view is not taken from a place he never is.</summary>
public partial class CityViewProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 30)
        {
            var people = Game.GetNodeOrNull<CityPeople>("CityPeople");
            if (people != null && people.NearestPerson(Game.PlayerNode.Position, out var pp))
            {
                GD.Print($"OWSVIEW nearestPerson=({pp.X:F1},{pp.Y:F2},{pp.Z:F1}) from=({Game.PlayerNode.Position.X:F0},{Game.PlayerNode.Position.Z:F0})");
                // stand 7 m from that person, on the road side, looking at them
                var dir = new Vector2(Game.PlayerNode.Position.X - pp.X, Game.PlayerNode.Position.Z - pp.Z);
                if (dir.Length() < 0.1f) dir = new Vector2(1f, 0f);
                dir = dir.Normalized();
                var cam = new Vector2(pp.X + dir.X * 7f, pp.Z + dir.Y * 7f);
                float gy = StreetBuilder.SurfaceY(cam.X, cam.Y) + WorldSettings.EyeHeight;
                Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Y);
                Game.PlayerNode.Yaw = Mathf.Atan2(-dir.X, -dir.Y) + Mathf.Pi;
                Game.PlayerNode.Pitch = -0.06f;
                GD.Print($"OWSVIEW standNearPerson=({cam.X:F1},{gy:F2},{cam.Y:F1}) yaw={Game.PlayerNode.Yaw:F2}");
            }
        }
        if (_f == 40)
        {
            var p = Game.PlayerNode.Position;
            float best = 1e9f, bx = 0f;
            foreach (var sx in StreetBuilder.NsX) { float d = Mathf.Abs(p.X - sx); if (d < best) { best = d; bx = sx; } }
            GD.Print($"OWSVIEW player=({p.X:F1},{p.Y:F2},{p.Z:F1}) nearestNsX={bx:F0} off={best:F1}m");
            float side = p.X >= bx ? 1f : -1f;
            float px = bx + side * (StreetBuilder.RoadHalf + StreetBuilder.PavementWidth * 0.5f);
            float gy = StreetBuilder.SurfaceY(px, p.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(px, gy, p.Z);
            Game.PlayerNode.Yaw = 0f;
            Game.PlayerNode.Pitch = -0.04f;
            GD.Print($"OWSVIEW stand=({px:F1},{gy:F2},{p.Z:F1}) yaw=0 fps={Engine.GetFramesPerSecond()}");
        }
        if (_f == 120)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-view.png");
            GD.Print($"OWSVIEW saved view fps={Engine.GetFramesPerSecond()}");
        }
        if (_f == 126) GetTree().Quit();
    }
}
