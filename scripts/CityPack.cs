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
    /// <summary>Footprint of each placed building (centre of its base and the map box's size), so other builders can
    /// put something against a wall instead of guessing where the walls are.</summary>
    public static readonly List<(Vector3 pos, Vector3 size, float yaw)> PlacedBoxes = new();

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

        // colour families: the pack ships four wall maps, so a building can take any of them without leaving the set
        var families = new Texture2D[]
        {
            GD.Load<Texture2D>("res://assets/pack/building_pack_cream.jpg"),
            GD.Load<Texture2D>("res://assets/pack/building_pack_brick.jpg"),
            GD.Load<Texture2D>("res://assets/pack/building_pack_yellow.jpg"),
            GD.Load<Texture2D>("res://assets/pack/building_pack_blue.jpg"),
        };
        var variantCache = new Dictionary<(string, int), Material[]>();
        int towers = 0, placed = 0, commercials = 0, apartments = 0;
        var famCount = new int[families.Length];
        var roofCount = new int[7];
        float vyMin = 9f, vyMax = 0f;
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
            // every building gets its own wall colour, its own floor count and its own rooftop, so two neighbours
            // are never the same asset: the seed is the placement index, so the city looks the same every run
            var rng = new System.Random(placed * 7919 + pick.Length * 131);
            int family = rng.Next(families.Length);
            float vy = 0.78f + (float)rng.NextDouble() * 0.62f;
            famCount[family]++; vyMin = Mathf.Min(vyMin, vy); vyMax = Mathf.Max(vyMax, vy);
            var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(scale, scale * vy, scale));
            // the pack's origin sits 1.2 m below its base, so the base lands on the footprint's ground
            var pos = new Vector3(centre.X, box.Min.Y + 1.2f * scale * vy, centre.Z);
            inst.Transform = new Transform3D(basis, pos);
            inst.Name = $"{pick}_{placed}";
            var mats = FamilyMaterials(variantCache, protoMesh, pick, family, families[family]);
            if (mats != null)
                for (int s2 = 0; s2 < mats.Length; s2++)
                    if (mats[s2] != null) inst.SetSurfaceOverrideMaterial(s2, mats[s2]);
            holder.AddChild(inst);
            Placed.Add(pos); PlacedKinds.Add(pick);
            PlacedBoxes.Add((new Vector3(pos.X, box.Min.Y, pos.Z), new Vector3(w, h, d), yaw));
            int rk = RoofDetail(holder, box.Min.Y + (ab.Size.Y - 1.2f) * scale * vy, centre, w, d, yaw, rng);
            roofCount[rk]++;
            placed++;
        }
        GD.Print($"OWSPACKBUILD boxes={boxes.Count} placed={placed} towers={towers} bandZ={bandZ:F0} half={bandHalf:F0}");
        GD.Print($"OWSPACKVAR families=[{string.Join(",", famCount)}] roof=[{string.Join(",", roofCount)}] vy={vyMin:F2}..{vyMax:F2}");
        return placed;
    }

    /// <summary>One set of surface materials per (model, colour family): the wall surfaces swap to the chosen family
    /// map, every other surface (windows, doors, trim) keeps its own, so the treatment carries over.</summary>
    private static Material[] FamilyMaterials(Dictionary<(string, int), Material[]> cache, MeshInstance3D proto,
        string pick, int family, Texture2D tex)
    {
        var key = (pick, family);
        if (cache.TryGetValue(key, out var cached)) return cached;
        var mesh = proto.Mesh;
        if (mesh == null) return null;
        var list = new Material[mesh.GetSurfaceCount()];
        for (int i = 0; i < list.Length; i++)
        {
            var mat = mesh.SurfaceGetMaterial(i) ?? proto.GetSurfaceOverrideMaterial(i);
            if (mat is StandardMaterial3D st && st.AlbedoTexture != null &&
                st.AlbedoTexture.ResourcePath.Contains("building_pack_"))
            {
                var copy = (StandardMaterial3D)st.Duplicate();
                copy.AlbedoTexture = tex;
                list[i] = copy;
            }
            else list[i] = mat;
        }
        cache[key] = list;
        return list;
    }

    /// <summary>Something on the roof, different per building: a water tank, a stair room, a hoarding, a solar panel
    /// or a couple of AC units. Not every building gets one, and the pick comes from the building's own seed.</summary>
    private static int RoofDetail(Node3D parent, float topY, Vector3 centre, float w, float d, float yaw, System.Random rng)
    {
        int kind = rng.Next(6);
        if (kind == 0) return kind;
        var root = new Node3D { Name = "Roof", Position = new Vector3(centre.X, topY, centre.Z), Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        float halfW = w * 0.5f, halfD = d * 0.5f;
        float ox = (float)(rng.NextDouble() - 0.5) * halfW * 0.8f;
        float oz = (float)(rng.NextDouble() - 0.5) * halfD * 0.8f;
        var grey = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.62f, 0.60f), Roughness = 0.85f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.32f, 0.34f), Roughness = 0.8f };
        switch (kind)
        {
            case 1:   // water tank on legs
            {
                var tank = new CylinderMesh { TopRadius = 1.1f, BottomRadius = 1.1f, Height = 1.7f, RadialSegments = 12 };
                root.AddChild(new MeshInstance3D { Mesh = tank, MaterialOverride = dark, Position = new Vector3(ox, 1.5f, oz) });
                for (int i = 0; i < 4; i++)
                {
                    float lx = ox + (i % 2 == 0 ? -0.6f : 0.6f), lz = oz + (i < 2 ? -0.6f : 0.6f);
                    root.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.7f, 0.14f) },
                        MaterialOverride = grey, Position = new Vector3(lx, 0.35f, lz),
                    });
                }
                break;
            }
            case 2:   // stair room
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(3.0f, 2.5f, 3.0f) },
                    MaterialOverride = grey, Position = new Vector3(ox, 1.25f, oz),
                });
                break;
            case 3:   // hoarding board on two posts
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(Mathf.Min(7f, w * 0.7f), 2.2f, 0.18f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.78f, 0.35f), Roughness = 0.7f },
                    Position = new Vector3(0f, 2.6f, -halfD * 0.4f),
                });
                break;
            case 4:   // solar panel, tilted
            {
                var p = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(Mathf.Min(5f, w * 0.6f), 0.09f, Mathf.Min(3.4f, d * 0.6f)) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.16f, 0.26f), Metallic = 0.5f, Roughness = 0.35f },
                    Position = new Vector3(ox, 1.0f, oz),
                };
                p.Rotation = new Vector3(0.42f, 0f, 0f);
                root.AddChild(p);
                break;
            }
            default:  // a couple of AC units on the roof edge
                for (int i = 0; i < 2; i++)
                    root.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.7f, 0.5f) },
                        MaterialOverride = grey,
                        Position = new Vector3(ox + i * 1.3f, 0.35f, oz),
                    });
                break;
        }
        return kind;
    }

    private static void Collect(Node n, Dictionary<string, MeshInstance3D> into)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null && !into.ContainsKey(n.Name)) into[n.Name] = mi;
        foreach (var c in n.GetChildren()) Collect(c, into);
    }
}
