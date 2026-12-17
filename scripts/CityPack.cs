using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace OpenWorldSeries;

/// <summary>Places the building pack's meshes on the new map's own building footprints, so the map's boxes become
/// textured buildings in the same places, the same orientation and on the same ground. Review pass: one street band.</summary>
public static class CityPack
{
    public record Box(Vector3 Min, Vector3 Max);

    /// <summary>Where the pack buildings actually landed, so a probe can stand next to one and photograph it.</summary>
    public static readonly List<Vector3> Placed = new();
    public static readonly List<string> PlacedKinds = new();

    public static List<Box> LoadBoxes(string path)
    {
        var list = new List<Box>();
        var text = FileAccess.GetFileAsString(path);
        if (string.IsNullOrEmpty(text)) return list;
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("boxes", out var boxes)) return list;
        foreach (var b in boxes.EnumerateArray())
        {
            var mn = b.GetProperty("min"); var mx = b.GetProperty("max");
            list.Add(new Box(new Vector3((float)mn[0].GetDouble(), (float)mn[1].GetDouble(), (float)mn[2].GetDouble()),
                             new Vector3((float)mx[0].GetDouble(), (float)mx[1].GetDouble(), (float)mx[2].GetDouble())));
        }
        return list;
    }

    /// <summary>Street band for the review pass: the east-west street at z = 250, 130 m either side.</summary>
    public static int Build(Node3D parent, float bandZ = 0f, float bandHalf = 5000f, int maxTowers = 2)
    {
        var ps = GD.Load<PackedScene>("res://assets/pack/building_pack.glb");
        if (ps == null) { GD.Print("OWSPACKBUILD scene missing"); return 0; }
        var boxes = LoadBoxes("res://assets/city2/buildings.json");
        var holder = new Node3D { Name = "CityPackBuildings" };
        parent.AddChild(holder);

        var proto = new Dictionary<string, MeshInstance3D>();
        var src = ps.Instantiate();
        foreach (var c in src.GetChildren()) Collect(c, proto);
        src.QueueFree();
        if (proto.Count == 0) { GD.Print("OWSPACKBUILD no meshes in the pack"); return 0; }

        int towers = 0, placed = 0, commercials = 0, apartments = 0;
        foreach (var box in boxes)
        {
            var size = box.Max - box.Min;
            var centre = (box.Min + box.Max) * 0.5f;
            if (Mathf.Abs(centre.Z - bandZ) > bandHalf) continue;
            float w = Mathf.Max(size.X, size.Z), d = Mathf.Min(size.X, size.Z), h = size.Y;

            string pick;
            if (h >= 40f && towers < maxTowers) { pick = "Tower"; towers++; }
            else if (w >= 25f) { pick = commercials < 8 ? "Commercial" : "Apartment"; commercials++; }
            else if (w >= 19f) { pick = apartments < 30 ? "Apartment" : "Shop_House"; apartments++; }
            else if (w >= 12f) pick = "Shop_House";
            else if (w >= 9.5f) pick = "House_TwoFloor";
            else pick = (placed % 2 == 0) ? "House_Tiled" : "House_Brick";
            if (!proto.TryGetValue(pick, out var protoMesh))
            {
                pick = "House_Tiled";
                if (!proto.TryGetValue(pick, out protoMesh)) continue;
            }

            var ab = protoMesh.GetAabb();
            float packW = Mathf.Max(ab.Size.X, ab.Size.Z), packD = Mathf.Min(ab.Size.X, ab.Size.Z);
            float scale = Mathf.Min(1.0f, Mathf.Min(w / Mathf.Max(packW, 0.01f), d / Mathf.Max(packD, 0.01f)));
            if (scale < 0.55f) continue;                      // the footprint is far too small for any of the pack
            float yaw = size.X >= size.Z ? 0f : Mathf.Pi * 0.5f;

            var inst = (MeshInstance3D)protoMesh.Duplicate();
            inst.Mesh = protoMesh.Mesh;
            var basis = new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale);
            // the pack's origin sits 1.2 m below its base, so the base lands on the footprint's ground
            var pos = new Vector3(centre.X, box.Min.Y + 1.2f * scale, centre.Z);
            inst.Transform = new Transform3D(basis, pos);
            inst.Name = $"{pick}_{placed}";
            holder.AddChild(inst);
            Placed.Add(pos); PlacedKinds.Add(pick);
            placed++;
        }
        GD.Print($"OWSPACKBUILD boxes={boxes.Count} placed={placed} towers={towers} bandZ={bandZ:F0} half={bandHalf:F0}");
        return placed;
    }

    private static void Collect(Node n, Dictionary<string, MeshInstance3D> into)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null && !into.ContainsKey(n.Name)) into[n.Name] = mi;
        foreach (var c in n.GetChildren()) Collect(c, into);
    }
}
