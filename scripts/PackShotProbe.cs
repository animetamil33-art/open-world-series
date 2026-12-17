using Godot;

namespace OpenWorldSeries;

/// <summary>--owspackshot: stand on the street a few metres from a placed pack building, at eye height, looking along
/// the street, so the base contact, the facing and the spacing can be judged from a frame.</summary>
public partial class PackShotProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        var pl = Game?.PlayerNode;
        if (pl == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 6)
        {
            if (CityPack.Placed.Count == 0) { GD.Print("OWSPACKSHOT nothing placed"); GetTree().Quit(); return; }
            // the placed building nearest the spawn, then a stand point 16 m from it on its street side
            var spawn = CityWorld.Spawn;
            int best = 0; float bd = 1e9f;
            for (int i = 0; i < CityPack.Placed.Count; i++)
            {
                var p = CityPack.Placed[i];
                float d = new Vector2(p.X - spawn.X, p.Z - spawn.Z).Length();
                if (d < bd) { bd = d; best = i; }
            }
            var t = CityPack.Placed[best];
            var stand = new Vector3(t.X + 16f, 0f, t.Z - 14f);
            stand.Y = MapImport.HeightAt(stand.X, stand.Z) + WorldSettings.EyeHeight;
            pl.Position = stand;
            var look = new Vector3(t.X, stand.Y - 0.4f, t.Z) - stand;
            pl.Yaw = Mathf.Atan2(-look.X, -look.Z);
            pl.Pitch = Mathf.Asin(Mathf.Clamp(look.Normalized().Y, -1f, 1f));
            pl.MoveX = 0f; pl.MoveY = 0f;
            GD.Print($"OWSPACKSHOT kind={CityPack.PlacedKinds[best]} target=({t.X:F1},{t.Y:F1},{t.Z:F1}) " +
                     $"stand=({stand.X:F1},{stand.Y:F2},{stand.Z:F1}) ground={MapImport.HeightAt(stand.X, stand.Z):F2}");
        }
        if (_f == 12) { using var im = Game.GetViewport().GetTexture().GetImage(); im.SavePng("/downloads/pack-street.png"); GD.Print("OWSPACKSHOT saved"); }
        if (_f == 16) GetTree().Quit();
    }
}
