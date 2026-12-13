using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    static readonly Mesh[] OrchardMeshes = new Mesh[4];
    static readonly string[] OrchardNames = { "red", "green", "golden", "young" };

    static readonly Mesh[] OrchardFruitMeshes = new Mesh[4];
    static readonly Vector3[][] OrchardFruitPoints = {
        new Vector3[] { new(2.60f,3.75f,0.03f), new(-2.17f,3.09f,0.25f), new(-0.26f,3.98f,-2.17f), new(0.94f,4.25f,2.19f), new(-0.78f,3.20f,2.02f), new(1.62f,3.68f,-1.72f), new(-1.57f,4.20f,-0.92f) },
        new Vector3[] { new(2.29f,3.28f,1.86f), new(-1.22f,3.64f,-2.57f), new(-2.34f,2.92f,1.37f), new(2.28f,3.77f,-2.07f), new(-0.52f,2.71f,2.13f), new(-2.08f,2.82f,-0.55f), new(0.87f,3.39f,2.52f) },
        new Vector3[] { new(-1.19f,2.67f,1.80f), new(1.45f,2.50f,-1.22f), new(-1.49f,2.84f,-1.43f), new(1.22f,2.71f,1.67f), new(-2.06f,2.57f,-0.06f) },
        new Vector3[] { new(-1.03f,2.36f,0.52f), new(1.14f,2.68f,0.17f), new(0.66f,2.87f,-0.70f), new(0.56f,2.79f,0.86f) }
    };
    readonly Dictionary<string,int> _orchardPicked = new();

    public OrchardTree AimedOrchard(Camera3D cam, float reach)
    {
        if (_orchardCount == 0 || cam == null) return null;
        Vector3 start = cam.GlobalPosition;
        var query = PhysicsRayQueryParameters3D.Create(start,start-cam.GlobalBasis.Z.Normalized()*reach,1u|2u|8u);
        query.CollideWithAreas = true;
        var hit=GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit["collider"].AsGodotObject() is Area3D area ? area.GetParent() as OrchardTree : null;
    }
    public bool PickOrchardApple(OrchardTree tree)
    {
        if (tree == null || tree.Left <= 0) return false;
        int picked=tree.Total-tree.Left+1;
        _orchardPicked[tree.Key]=picked;
        tree.Restore(picked);
        return true;
    }
    public Dictionary<string,int> OrchardSave() => _orchardPicked.Count == 0 ? null : new(_orchardPicked);
    public void LoadOrchardSave(Dictionary<string,int> picked)
    {
        _orchardPicked.Clear();
        if (picked != null) foreach(var entry in picked) if(entry.Value>0) _orchardPicked[entry.Key]=Mathf.Min(entry.Value,7);
        foreach(var node in FindChildren("Orchard_*","MeshInstance3D",true,false))
            if(node is OrchardTree tree) tree.Restore(_orchardPicked.GetValueOrDefault(tree.Key));
    }
    int _orchardCount;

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

    Vector2[] AddOrchard(Node3D root, Vector2 origin, List<Vector2> pts,
        List<(int Start, int End, Ford Span)> fords, ulong key)
    {
        if (!OrchardSites(origin, pts, fords, out var sites, out var centre)) return null;
        var group = new Node3D { Name = "AppleOrchard" };
        _trailTreeMat ??= new StandardMaterial3D {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1f, MetallicSpecular = 0f,
        };
        var along = (sites[1] - sites[0]).Normalized();
        void Tree(int variant, Vector2 p, int index)
        {
            var mesh = OrchardMesh(variant);
            var fruit = OrchardFruitMeshes[variant] ??= LoadOrchardMesh($"res://assets/orchard/fruit_{OrchardNames[variant]}.glb");
            if (mesh == null || fruit == null) return;
            ulong h = Hash(key, index, 10019);
            var instance = new OrchardTree {
                Key = $"{key:x16}:{index}",
                Name = $"Orchard_{OrchardNames[variant]}_{index}", Mesh = mesh, MaterialOverride = _trailTreeMat,
                Position = new Vector3(p.X, Ground(origin.X+p.X, origin.Y+p.Y)-0.13f, p.Y),
                Rotation = new Vector3(0, (h & 255UL)/256f*Mathf.Tau, 0),
                VisibilityRangeEnd = 85f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            instance.SetMeta("orchard_variant", variant);
            instance.SetFruit(fruit,OrchardFruitPoints[variant],_trailTreeMat,_orchardPicked.GetValueOrDefault(instance.Key));
            group.AddChild(instance);
        }
        for (int i = 0; i < sites.Length; i++)
        {
            int n = i % 8;
            int variant = n == 5 ? i / 8 : (i == 7 && (key & 3UL) == 0 ? 2 : 3);
            Tree(variant, sites[i], i);
        }
        group.SetMeta("orchard_centre", centre);
        group.SetMeta("orchard_along", along);
        group.TreeEntered += () => _orchardCount++;
        group.TreeExited += () => _orchardCount--;
        root.AddChild(group);
        return sites;
    }
}
