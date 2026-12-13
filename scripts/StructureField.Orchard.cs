using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    static readonly Mesh[] OrchardMeshes = new Mesh[4];
    static readonly string[] OrchardNames = { "red", "green", "golden", "young" };

    public static Mesh OrchardMesh(int variant) => OrchardMeshes[variant] ??=
        LoadOrchardMesh($"res://assets/orchard/apple_{OrchardNames[variant]}.glb");

    static Mesh LoadOrchardMesh(string path)
    {
        var source = GD.Load<PackedScene>(path)?.Instantiate();
        if (source == null) return null;
        var node = source as MeshInstance3D ?? (source.GetChildCount() == 1 ? source.GetChild(0) as MeshInstance3D : null);
        Mesh result = node?.Mesh;
        source.Free();
        return result;
    }

    // One patch of each colour, paired on the same dry approach. Skip the orchard if a site would
    // put even one trunk in the water, on the footpath, or inside the village buildings.
    public static bool OrchardSites(Vector2 origin, List<Vector2> pts, List<(int Start, int End, Ford Span)> fords,
        out Vector2[] spots, out Vector2 pathCentre)
    {
        spots = null; pathCentre = default;
        for (int k = 9; k < Mathf.Min(pts.Count - 9, 21); k += 2)
        {
            if (fords.Exists(f => k >= f.Start - 8 && k <= f.End + 8)) continue;
            var along = (pts[k+1] - pts[k-1]).Normalized();
            var side = new Vector2(-along.Y, along.X);
            var trial = new Vector2[16]; bool ok = true;
            for (int colour = 0; colour < 2 && ok; colour++)
                for (int n = 0; n < 8 && ok; n++)
                {
                    int row = n / 4, column = n % 4;
                    float alongOffset = (column - 1.5f) * 8f + row * 3.5f;
                    var p = pts[k] + along * alongOffset + side * (colour == 0 ? -1 : 1) * (row == 0 ? 5.1f : 12.8f);
                    ok = p.LengthSquared() > 24f * 24f && TrackDistance(p, pts) > 4.3f && TreeFooting(origin+p, 1.9f);
                    trial[colour * 8 + n] = p;
                }
            if (ok) { spots = trial; pathCentre = pts[k]; return true; }
        }
        return false;
    }

    static Vector2[] AddOrchard(Node3D root, Vector2 origin, List<Vector2> pts,
        List<(int Start, int End, Ford Span)> fords, ulong key)
    {
        if (!OrchardSites(origin, pts, fords, out var sites, out var centre)) return null;
        var group = new Node3D { Name = "AppleOrchard" };
        _trailTreeMat ??= new StandardMaterial3D {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1f, MetallicSpecular = 0f,
        };
        var along = (sites[1] - sites[0]).Normalized();
        void Tree(int variant, Vector2 p, float scale, int index)
        {
            var mesh = OrchardMesh(variant);
            if (mesh == null) return;
            ulong h = Hash(key, index, 10019);
            var instance = new MeshInstance3D {
                Name = $"Orchard_{OrchardNames[variant]}_{index}", Mesh = mesh, MaterialOverride = _trailTreeMat,
                Position = new Vector3(p.X, Ground(origin.X+p.X, origin.Y+p.Y)-0.13f, p.Y),
                Scale = Vector3.One * scale, Rotation = new Vector3(0, (h & 255UL)/256f*Mathf.Tau, 0),
                VisibilityRangeEnd = 85f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            instance.SetMeta("orchard_variant", variant);
            group.AddChild(instance);
        }
        for (int i = 0; i < sites.Length; i++)
        {
            int n = i % 8;
            int variant = n == 5 ? i / 8 : (i == 7 && (key & 3UL) == 0 ? 2 : 3);
            float scale = variant == 3 ? 0.82f + (i % 4) * 0.04f : 0.72f;
            Tree(variant, sites[i], scale, i);
        }
        group.SetMeta("orchard_centre", centre);
        group.SetMeta("orchard_along", along);
        root.AddChild(group);
        return sites;
    }
}
