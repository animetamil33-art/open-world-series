using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>--owsfloor: the town floor was two map-wide duplicate planes sitting 1 cm above the real street.
/// Hide them, stand on the raised pavement at eye height looking along it, and take the same frame twice -
/// finish off, finish on - with the kerb, the road and a shopfront step in shot.</summary>
public partial class FloorProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;
    private CityTiles _city;
    private readonly List<MeshInstance3D> _dupes = new();

    public override void _Process(double delta)
    {
        _f++;
        _city ??= Game?.GetNodeOrNull<CityTiles>("World/City");
        if (_city == null) { if (_f > 60) GetTree().Quit(); return; }
        if (_f == 12)
        {
            HideDuplicatePlanes(Game.GetTree().Root);
            GD.Print($"OWSFLOOR duplicate planes hidden={_dupes.Count}");
            foreach (var d in _dupes)
            {
                var a = d.GlobalTransform * d.GetAabb();
                var act = d.GetActiveMaterial(0);
                var tex = act is StandardMaterial3D st && st.AlbedoTexture != null ? st.AlbedoTexture.ResourcePath : "-";
                GD.Print($"OWSFLOOR dupe path={d.GetPath()} top={a.End.Y:F2} span=({a.Size.X:F0}x{a.Size.Z:F0}) " +
                         $"active={(act?.GetType().Name ?? "null")} tex={tex}");
            }
            float top = 15.57f;   // the raised pavement band; the walk height under it is 14.66, so this is its own surface
            var stand = new Vector3(-127.0f, top + WorldSettings.EyeHeight, 83.5f);
            var pl = Game.PlayerNode;
            pl.Position = stand;
            pl.Yaw = Mathf.Atan2(1f, 0f);
            pl.Pitch = -0.13f;
            pl.MoveX = 0f; pl.MoveY = 0f;
            GD.Print($"OWSFLOOR stand=({stand.X:F2},{stand.Y:F2},{stand.Z:F2}) yaw={pl.Yaw:F2} eye={WorldSettings.EyeHeight:F2}");
        }
        if (_f == 20)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-pave-plain.png");
            GD.Print("OWSFLOOR saved plain");
        }
        if (_f == 26)
        {
            int g = _city.ApplyGroundMaterial(false, 0.75f, 0.55f);
            int r = _city.ApplyGroundMaterial(true, 0.62f, 0.34f);
            GD.Print($"OWSFLOOR finished town={g} roads={r}");
        }
        if (_f == 34)
        {
            using var im = Game.GetViewport().GetTexture().GetImage();
            im.SavePng("/downloads/city-pave-finish.png");
            GD.Print("OWSFLOOR saved finish");
        }
        if (_f == 40) GetTree().Quit();
    }

    private void HideDuplicatePlanes(Node n)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            var a = mi.GlobalTransform * mi.GetAabb();
            if (a.Size.X >= 700f && a.Size.Z >= 700f) { mi.Visible = false; _dupes.Add(mi); }
        }
        foreach (var c in n.GetChildren()) HideDuplicatePlanes(c);
    }
}
