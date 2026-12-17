using Godot;

namespace OpenWorldSeries;

/// <summary>--owspack: load the building pack as an imported scene and print what each of its meshes actually is -
/// size, surface count and whether a texture survived the import - before any of it is placed in the world.</summary>
public partial class PackProbe : Node
{
    public OpenWorldSeries.Main Game;
    private int _f;

    public override void _Process(double delta)
    {
        _f++;
        if (_f != 5) { if (_f > 12) GetTree().Quit(); return; }
        var ps = GD.Load<PackedScene>("res://assets/pack/building_pack.glb");
        if (ps == null) { GD.Print("OWSPACK load failed"); GetTree().Quit(); return; }
        var root = ps.Instantiate();
        int n = 0;
        Walk(root, ref n);
        GD.Print($"OWSPACK meshes={n}");
        root.QueueFree();
        GetTree().Quit();
    }

    private void Walk(Node node, ref int n)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            n++;
            var a = mi.GetAabb();
            var mat = mi.GetActiveMaterial(0);
            string tex = "-";
            if (mat is BaseMaterial3D bm && bm.AlbedoTexture != null) tex = bm.AlbedoTexture.ResourcePath;
            GD.Print($"OWSPACK name={node.Name} size=({a.Size.X:F1}x{a.Size.Y:F1}x{a.Size.Z:F1}) " +
                     $"min=({a.Position.X:F2},{a.Position.Y:F2},{a.Position.Z:F2}) surfaces={mi.Mesh.GetSurfaceCount()} " +
                     $"mat={mat?.GetType().Name ?? "null"} tex={tex} tris={CountTris(mi.Mesh)}");
        }
        foreach (var c in node.GetChildren()) Walk(c, ref n);
    }

    private static int CountTris(Mesh m)
    {
        int t = 0;
        for (int s = 0; s < m.GetSurfaceCount(); s++)
            if (m.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Index].AsInt32Array() is int[] idx && idx.Length > 0) t += idx.Length / 3;
        return t;
    }
}
