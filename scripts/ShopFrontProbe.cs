using Godot;

namespace OpenWorldSeries;

/// <summary>--owsshopfront: stand on the pavement in front of a building with a street frontage and photograph the
/// ground floor, so the shopfront's depth, its lit interior and its doorway can be judged from where he walks.</summary>
public partial class ShopFrontProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private static Node Find(Node n, string name)
    {
        if (n.Name == name) return n;
        foreach (var c in n.GetChildren())
        {
            var r = Find(c, name);
            if (r != null) return r;
        }
        return null;
    }

    public override void _Process(double delta)
    {
        _f++;
        if (_f == 18) Game.GameMinutes = 11 * 60 + 45;
        if (_f == 20)
        {
            var boxes = CityPack.LoadBoxes("res://assets/city2/buildings.json");
            if (boxes.Count == 0) { GD.Print("OWSSHOPFRONT no boxes"); GetTree().Quit(); return; }
            var spawn = new Vector3(CityWorld.Spawn.X, 0f, CityWorld.Spawn.Z);
            float bestScore = float.MaxValue;
            Vector3 cam = Vector3.Zero, look = Vector3.Zero, faceAt = Vector3.Zero;
            bool found = false;
            foreach (var b in boxes)
            {
                float cx = (b.Min.X + b.Max.X) * 0.5f, cz = (b.Min.Z + b.Max.Z) * 0.5f;
                float bestD = float.MaxValue, line = 0f;
                bool ns = true;
                foreach (var sx in StreetBuilder.NsX) { float d = Mathf.Abs(cx - sx); if (d < bestD) { bestD = d; line = sx; ns = true; } }
                foreach (var sz in StreetBuilder.EwZ) { float d = Mathf.Abs(cz - sz); if (d < bestD) { bestD = d; line = sz; ns = false; } }
                if (bestD > 45f) continue;
                // the frontage face and the way it looks
                Vector3 face, outward;
                float width;
                if (ns)
                {
                    bool east = cx > line;
                    float fx = east ? b.Min.X : b.Max.X;
                    face = new Vector3(fx, 0f, cz);
                    outward = new Vector3(east ? -1f : 1f, 0f, 0f);
                    width = b.Max.Z - b.Min.Z;
                }
                else
                {
                    bool south = cz > line;
                    float fz = south ? b.Min.Z : b.Max.Z;
                    face = new Vector3(cx, 0f, fz);
                    outward = new Vector3(0f, 0f, south ? -1f : 1f);
                    width = b.Max.X - b.Min.X;
                }
                if (width < 5f) continue;
                // prefer a frontage on the street he spawns in, then the nearest one
                float dSpawn = new Vector2(face.X - spawn.X, face.Z - spawn.Z).Length();
                if (dSpawn > 220f) continue;
                // a frontage on a raised bank cannot be photographed from the pavement, so prefer one that is not
                float drop = Mathf.Abs(MapImport.HeightAt(face.X, face.Z) - MapImport.HeightAt(face.X + outward.X * 12f, face.Z + outward.Z * 12f));
                float score = dSpawn + (width < 8f ? 20f : 0f) + drop * 60f;
                if (score >= bestScore) continue;
                bestScore = score;
                float cy = MapImport.HeightAt(face.X, face.Z) + StreetBuilder.PaveY + WorldSettings.EyeHeight;
                cam = face + outward * 12f;
                cam.Y = cy;
                faceAt = face;
                look = face + outward * -1.2f;
                look.Y = cy - 0.35f;
                found = true;
            }
            if (!found) { GD.Print("OWSSHOPFRONT no frontage found"); GetTree().Quit(); return; }
            float gy = Game.PlayerNode.GroundHeight(cam.X, cam.Z) + WorldSettings.EyeHeight;
            Game.PlayerNode.Position = new Vector3(cam.X, gy, cam.Z);
            Game.PlayerNode.Yaw = Mathf.Atan2(-(look.X - cam.X), -(look.Z - cam.Z));
            Game.PlayerNode.Pitch = -0.06f;
            GD.Print($"OWSSHOPFRONT face=({faceAt.X:F1},{faceAt.Z:F1}) cam=({cam.X:F1},{gy:F2},{cam.Z:F1})");
        }
        if (_f == 42)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/shopfront-depth.png");
            GD.Print("OWSSHOPFRONT saved shopfront-depth");
        }
        if (_f > 46) GetTree().Quit();
    }
}
