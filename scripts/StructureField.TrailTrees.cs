using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    public const int MaxTrailTrees = 13, MaxVillageTrees = 9;
    static readonly string[] TrailTreeFiles = {
        "01_classic", "02_wide", "03_tall", "04_leaning", "05_twin_crown", "06_layered",
        "07_young_small", "08_ancient_giant", "09_dome", "10_column", "11_s_curve", "12_bush_tree"
    };
    static readonly int[] FieldTrees = { 0, 1, 2, 3, 4, 5, 8, 9, 10 };
    static readonly Mesh[] TrailTreeMeshes = new Mesh[12];
    static StandardMaterial3D _trailTreeMat;
    public static string TrailTreeName(int model) => TrailTreeFiles[model];
    public static Mesh TrailTreeMesh(int model)
    {
        if (TrailTreeMeshes[model] != null) return TrailTreeMeshes[model];
        var scene = GD.Load<PackedScene>($"res://assets/trail_trees/{TrailTreeFiles[model]}.glb");
        if (scene == null) return null;
        var source = scene.Instantiate();
        var mesh = (source as MeshInstance3D) ?? (source.GetChildCount() == 1 ? source.GetChild(0) as MeshInstance3D : null);
        TrailTreeMeshes[model] = mesh?.Mesh;
        source.Free();
        return TrailTreeMeshes[model];
    }

    // Median visible top above ground of the old seed-7 forest near the test trail (5.710 m).
    public const float ImportedTreeHeight = 5.71f;
    public static float ImportedTreeScale(Mesh mesh) => ImportedTreeHeight / Mathf.Max(0.01f, mesh.GetAabb().End.Y);
    public static StandardMaterial3D ImportedTreeMaterial => _trailTreeMat ??= new StandardMaterial3D {
        VertexColorUseAsAlbedo=true, ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode=BaseMaterial3D.CullModeEnum.Disabled, Roughness=1f, MetallicSpecular=0f,
    };

    static bool TreeFooting(Vector2 p, float radius)
    {
        float y = Ground(p.X, p.Y);
        for (int k = 0; k < 5; k++)
        {
            Vector2 q = k == 4 ? p : p + Vector2.Right.Rotated(k * Mathf.Pi / 2f) * radius;
            if (!DryGround(q.X, q.Y) || Mathf.Abs(Ground(q.X, q.Y) - y) > 0.75f) return false;
        }
        return true;
    }

    static MeshInstance3D PlaceTrailTree(Node3D root, Vector2 origin, Vector2 p, int model, ulong key)
    {
        var mesh = TrailTreeMesh(model);
        if (mesh == null) return null;
        var v = p - origin;
        var tree = new MeshInstance3D {
            Name = $"TrailTree{model + 1:00}", Mesh = mesh, MaterialOverride = ImportedTreeMaterial,
            Position = new Vector3(v.X, Ground(p.X, p.Y) - (model == 10 ? 0.25f : 0.12f), v.Y),
            Rotation = new Vector3(0f, ((key >> 24) & 255UL) / 256f * Mathf.Tau, 0f),
            Scale = Vector3.One * ImportedTreeScale(mesh), VisibilityRangeEnd = model == 7 ? 135f : 92f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        tree.SetMeta("tree_variant", model);
        root.AddChild(tree);
        return tree;
    }

    static float TrackDistance(Vector2 point, List<Vector2> pts)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector2 from = pts[i], d = pts[i + 1] - from;
            float t = Mathf.Clamp(d.Dot(point - from) / d.LengthSquared(), 0, 1);
            best = Mathf.Min(best, point.DistanceSquaredTo(from + d * t));
        }
        return Mathf.Sqrt(best);
    }

    static void TrailTrees(Node3D root, Vector2 origin, List<Vector2> pts,
        List<(int Start, int End, Ford Span)> fords, ulong key, Vector2[] orchard)
    {
        var group = new Node3D { Name = "TrailTrees" };
        int placed = 0;
        for (int k = 4; k < pts.Count - 4 && placed < MaxTrailTrees; k += 6)
        {
            if (fords.Exists(f => k >= f.Start - 2 && k <= f.End + 2)) continue;
            ulong h = Hash(key, k, 9901);
            Vector2 d = (pts[k + 1] - pts[k - 1]).Normalized(), side = new(-d.Y, d.X);
            bool small = (h & 3UL) < 2;
            int model = small ? ((h & 4UL) == 0 ? 6 : 11) : FieldTrees[(int)((h >> 7) % (ulong)FieldTrees.Length)];
            for (int flip = 0; flip < 2; flip++)
            {
                var p = pts[k] + side * (((h & 8UL) == 0) == (flip == 0) ? 1 : -1) * (small ? 5.6f : 10.5f);
                if (orchard != null && Array.Exists(orchard, v => p.DistanceSquaredTo(v) < 7f*7f)) continue;
                if (TrackDistance(p, pts) < (small ? 4.7f : 7.8f) || !TreeFooting(origin + p, 1.9f)) continue;
                PlaceTrailTree(group, origin, origin + p, model, h);
                placed++; break;
            }
        }
        if (group.GetChildCount() > 0) root.AddChild(group); else group.Free();
    }

    static void VillageTrees(Node3D root, Vector2 origin, ulong key, List<Vector2> track, Vector2[] orchard)
    {
        var group = new Node3D { Name = "VillageTrees" };
        var placed = new List<Vector2>();
        for (int k = 0; k < 17 && placed.Count < MaxVillageTrees; k++)
        {
            ulong h = Hash(key, k, 9902);
            bool giant = k < 3 && placed.Count == 0;
            bool small = !giant && k % 3 == 1;
            int model = giant ? 7 : small ? (k % 2 == 0 ? 6 : 11) : FieldTrees[(k + (int)(key & 255UL)) % FieldTrees.Length];
            float r = (giant ? 66f : small ? 25f : 39f) + ((h >> 12) & 255UL) / 255f * 13f;
            var p = Vector2.Right.Rotated(k * 2.39996f + (key & 255UL) / 255f * Mathf.Tau) * r;
            if (orchard != null && Array.Exists(orchard, v => p.DistanceSquaredTo(v) < 8f*8f)) continue;
            if ((track != null && TrackDistance(p, track) < 9f) || placed.Exists(v => p.DistanceSquaredTo(v) < 11f * 11f)
                || !TreeFooting(origin + p, giant ? 3.8f : 2.0f)) continue;
            if (PlaceTrailTree(group, origin, p + origin, model, h) != null) placed.Add(p);
        }
        if (group.GetChildCount() > 0) root.AddChild(group); else group.Free();
    }
}
