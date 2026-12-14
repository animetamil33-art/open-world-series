using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

/// <summary>b138: the player's nine village buildings, at 1:1 in metres exactly as he sent them, replacing the
/// procedural huts and the drawn well. Each file carries one animation and this is what each of them is, read from
/// the file: the five houses open a Door, the watchtower waves a Flag, the well draws a Bucket, the windmill turns
/// its Blades. Doors open because he is at them and close after him; the flag, the bucket and the blades run on
/// their own, because those are the things that make a place look lived in.</summary>
public static class VillageBuildings
{
    /// <summary>b144: every house footprint in world space, so the grass scatter can skip the inside of a house.</summary>
    public static readonly System.Collections.Generic.List<(Vector2 centre, float hx, float hz)> Footprints = new();

    public const string Dir = "res://assets/village/";
    public static readonly string[] All = { "cottage", "family_house", "inn", "bakery", "blacksmith", "market_stall", "well", "watchtower", "windmill" };
    public static readonly string[] Homes = { "cottage", "family_house" };
    public static readonly string[] Specials = { "inn", "bakery", "blacksmith" };

    /// <summary>b139: the light wood face that goes on the inside of his door leaf only.</summary>
    public static readonly StandardMaterial3D LeafFaceMat = new() { AlbedoColor = new Color("a9855f"), Roughness = 0.9f };

    public const float DoorReach = 3.6f;      // he is at the door
    public const float DoorSeconds = 0.9f;    // and it takes this long to swing
    public const float DoorWidth = 1.30f;     // the gap in the wall, wider than the 1.10 m leaf

    /// <summary>b139: his buildings scaled up uniformly on every axis, from measurements rather than by eye.
    /// His character stands 1.65 m in a 0.56 m wide capsule with his eye at 1.70 m. At 1.35 the doorway is
    /// 1.76 m wide and its head is at 3.24 m, the room inside is 4.70 m square with the ceiling at 2.70 m,
    /// so he has 0.60 m of shoulder clearance either side at the door, 0.92 m above his head inside, and a
    /// villager can stand beside him without touching him or a wall. The lining, the floor, the light range
    /// and the doorway collision all take the same factor, so nothing goes out of proportion.</summary>
    public const float BuildScale = 1.35f;

    /// <summary>The one animation in each file, by name.</summary>
    public static string AnimationFor(string file) => file switch
    {
        "cottage" or "family_house" or "inn" or "bakery" or "blacksmith" => "OpenDoor",
        "watchtower" => "Wave",
        "well" => "DrawWater",
        "windmill" => "Spin",
        _ => null
    };

    public static bool HasDoor(string file) => AnimationFor(file) == "OpenDoor";

    /// <summary>One building: his model, its base on the ground, its own animation wired, and collision that stops
    /// him at the walls and lets him through the doorway.</summary>
    public static Node3D Build(string file, out HeroModels.Info info)
    {
        var root = new Node3D { Name = file };
        var model = HeroModels.Spawn(root, file, out info, dir: Dir);
        if (!info.Ok) return root;
        // b139: uniform scale about the model's own base, so his proportions are kept and he still stands on the ground
        float bs = BuildScale;
        model.Scale = Vector3.One * bs;
        model.Position = new Vector3(-(info.Min.X + info.Max.X) * 0.5f, -info.Min.Y, -(info.Min.Z + info.Max.Z) * 0.5f) * bs;

        float w = info.Size.X * bs, d = info.Size.Z * bs, h = info.Size.Y * bs;
        string anim = AnimationFor(file);
        if (anim != null && info.Anim != null && info.Anim.HasAnimation(anim))
        {
            if (HasDoor(file))
            {
                // the door is opened by his presence, not by the world running
                var door = new VillageDoor { Name = "DoorDrive", Player = info.Anim, Length = (float)info.Anim.GetAnimation(anim).Length };
                root.AddChild(door);
            }
            else
            {
                HeroModels.Loop(info, anim);   // flag, bucket, blades: they never stop
            }
        }
        AddCollision(root, file, w, d, h);
        if (HasDoor(file)) AddLining(root, file, w, d, h);
        return root;
    }

    // b139: his houses are open shells, so the inside shows the sky and the ground between the wall panels.
    // This lines the inside with flat panels in a warm plaster tone, closing the four sides and the ceiling,
    // with a real wooden floor above the highest ground under the house and a soft daylight fill. His meshes
    // and his vertex colours are not touched: this lining is our geometry, so its colour is ours to choose.
    static void AddLining(Node3D root, string file, float w, float d, float h)
    {
        // --owsnolining builds the same village at the same scale with no interior at all, so the outside
        // frame can be compared against a build that has nothing of ours in it.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnolining") >= 0) return;
        var lining = new HouseInterior { Name = "Lining", W = w, D = d, H = h, S = BuildScale, Bounds = ModelBounds(root) };
        root.AddChild(lining);
    }

    /// <summary>His model's own bounding box in the building root's space, measured from the meshes themselves
    /// after the uniform scale. Everything we add inside the house is clamped to this, so nothing of ours can
    /// ever stand outside his building, whatever his panels do.</summary>
    public static Aabb ModelBounds(Node3D root)
    {
        var model = root.GetChildren().OfType<Node3D>().FirstOrDefault(n => n.Name != "Solid" && n.Name != "DoorDrive" && n.Name != "Lining");
        var box = new Aabb(); bool any = false;
        if (model == null) return new Aabb(new Vector3(-2, 0, -2), new Vector3(4, 3, 4));
        foreach (var mi in model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (mi.Mesh == null) continue;
            var a = mi.Transform * mi.GetAabb();          // model-local
            a = new Aabb(a.Position + model.Position, a.Size); // root space (model carries the scale and offset)
            box = any ? box.Merge(a) : a; any = true;
        }
        return any ? box : new Aabb(new Vector3(-2, 0, -2), new Vector3(4, 3, 4));
    }

    /// <summary>Walls stop him, the doorway lets him through, and the solid pieces (well, stall, tower, mill tower)
    /// stop him at their footprint so he can neither walk through them nor stand inside them.</summary>
    static void AddCollision(Node3D root, string file, float w, float d, float h)
    {
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        float t = 0.32f * BuildScale;          // wall thickness, scaled with the building
        float hw = w * 0.5f, hd = d * 0.5f;
        void Box(Vector3 centre, Vector3 size) =>
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });

        if (HasDoor(file))
        {
            Box(new Vector3(0, h * 0.5f, -hd), new Vector3(w, h, t));                 // back wall
            Box(new Vector3(-hw, h * 0.5f, 0), new Vector3(t, h, d));                 // left wall
            Box(new Vector3(hw, h * 0.5f, 0), new Vector3(t, h, d));                  // right wall
            float half = DoorWidth * BuildScale * 0.5f;
            float side = Mathf.Max(0.05f, (w * 0.5f - half) * 0.5f);
            Box(new Vector3(-(half + side), h * 0.5f, hd), new Vector3(side * 2f, h, t));   // front, left of the door
            Box(new Vector3(half + side, h * 0.5f, hd), new Vector3(side * 2f, h, t));      // front, right of the door
            float headY = 2.4f * BuildScale;
            float lintel = Mathf.Max(0.2f * BuildScale, h - headY);
            Box(new Vector3(0, headY + lintel * 0.5f, hd), new Vector3(DoorWidth * BuildScale, lintel, t)); // above the doorway
        }
        else
        {
            // nothing to walk into: the well mouth, the stall, the tower and the mill are solid at the base
            float baseH = Mathf.Min(h, file == "windmill" ? 1.6f : 1.5f);
            Box(new Vector3(0, baseH * 0.5f, 0), new Vector3(w * 0.92f, baseH, d * 0.92f));
            if (file is "watchtower" or "windmill")
                Box(new Vector3(0, h * 0.5f, 0), new Vector3(w * 0.55f, h, d * 0.55f));    // the tower itself
        }
        root.AddChild(body);
    }
}

/// <summary>b138: a village door opens while he is standing at it and swings shut behind him. It drives the file's
/// own OpenDoor animation from a timer rather than letting it free-run, so no village ever looks haunted.</summary>
public partial class VillageDoor : Node3D
{
    public AnimationPlayer Player;
    public float Length = 3f;
    float _t;
    Player _player;

    public override void _Ready() => CallDeferred(nameof(AttachLeafFace));

    /// <summary>b139: his door leaf is near-black on both faces. This adds a light wood panel on the INSIDE face
    /// only, parented to the leaf node his own OpenDoor animation rotates, so it swings with the door and his
    /// exterior face is untouched.</summary>
    void AttachLeafFace()
    {
        var model = GetParent() as Node3D;
        var leaf = model?.FindChild("Door", true, false) as Node3D;
        if (leaf == null) { GD.Print("OWSLEAF no leaf node found"); return; }
        var box = new Aabb(); bool any = false;
        if (leaf is MeshInstance3D self && self.Mesh != null) { box = self.GetAabb(); any = true; }
        foreach (var mi in leaf.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        { if (mi.Mesh == null) continue; var a = mi.Transform * mi.GetAabb(); box = any ? box.Merge(a) : a; any = true; }
        if (!any) { GD.Print($"OWSLEAF {leaf.Name} is a {leaf.GetType().Name} with no mesh anywhere"); return; }
        var c = box.GetCenter(); var sz = box.Size;
        int axis = (sz.X <= sz.Y && sz.X <= sz.Z) ? 0 : (sz.Y <= sz.Z ? 1 : 2);   // the leaf's thickness axis
        // which face looks into the room: his own box, and the room centre, decide it. No winding involved.
        var roomLocal = leaf.ToLocal(model.GlobalPosition + Vector3.Up * 1.20f);
        float delta = axis == 0 ? roomLocal.X - c.X : axis == 1 ? roomLocal.Y - c.Y : roomLocal.Z - c.Z;
        float sign = delta < 0f ? -1f : 1f;
        float half = (axis == 0 ? sz.X : axis == 1 ? sz.Y : sz.Z) * 0.5f;
        var size = sz * 0.94f;
        var pos = c;
        if (axis == 0) { size.X = 0.02f; pos.X = c.X + sign * (half + 0.06f); }
        else if (axis == 1) { size.Y = 0.02f; pos.Y = c.Y + sign * (half + 0.06f); }
        else { size.Z = 0.02f; pos.Z = c.Z + sign * (half + 0.06f); }

        // cross-check only: the ray from inside the room should land on that same face, within 5 cm
        MeshInstance3D leafMesh = leaf as MeshInstance3D;
        if (leafMesh?.Mesh == null)
            foreach (var mi in leaf.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                if (mi.Mesh != null) { leafMesh = mi; break; }
        if (leafMesh?.Mesh != null)
        {
            var targetW = leaf.ToGlobal(c);
            var fromW = model.GlobalPosition + Vector3.Up * 1.45f;
            var dirW = (targetW - fromW).Normalized();
            if (HouseInterior.RayMeshAny(leafMesh, fromW, dirW, 14f, out var hitW, out _))
            {
                var faceW = leaf.ToGlobal(pos);
                float gap = hitW.DistanceTo(faceW);
                GD.Print($"OWSLEAF {model.Name} ray-vs-box gap={gap:F3} {(gap > 0.05f ? "DISAGREE" : "agree")} hit=({hitW.X:F2},{hitW.Y:F2},{hitW.Z:F2}) face=({faceW.X:F2},{faceW.Y:F2},{faceW.Z:F2})");
            }
            else GD.Print($"OWSLEAF {model.Name} ray missed (box placement stands)");
        }
        leaf.AddChild(new MeshInstance3D
        {
            Name = "LeafFace",
            Mesh = new BoxMesh { Size = size, Material = VillageBuildings.LeafFaceMat },
            // layer 2 as well as 1: the interior fill light only carries layer 2, so a layer-1-only panel
            // sits in his roof's shadow and renders black, which is exactly what it did until now
            Layers = 1u | (1u << 1),
            Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        GD.Print($"OWSLEAF {model.Name} axis={axis} sign={sign:F0} half={half:F3} size=({size.X:F2},{size.Y:F2},{size.Z:F2}) localPos=({pos.X:F2},{pos.Y:F2},{pos.Z:F2})");
    }

    public override void _Process(double delta)
    {
        _player ??= GetTree()?.Root?.FindChild("Player", true, false) as Player;
        bool near = _player != null && _player.GlobalPosition.DistanceTo(GlobalPosition) < VillageBuildings.DoorReach;
        _t = Mathf.Clamp(_t + (near ? 1f : -1f) * (float)delta / VillageBuildings.DoorSeconds, 0f, 1f);
        HeroModels.Seek(Player, "OpenDoor", _t * Length);
    }

    /// <summary>The same thing, driven by hand, so a frame can be taken at a known point of the swing.</summary>
    public void Pose(float open01)
    {
        _t = Mathf.Clamp(open01, 0f, 1f);
        HeroModels.Seek(Player, "OpenDoor", _t * Length);
    }

    public float Open => _t;
}

/// <summary>b139: the inside of one of his houses. Panels in a warm plaster tone, a ceiling a shade darker,
/// a wooden floor sitting above the highest ground under the footprint, and a soft fill that only burns in
/// daylight, so the room is readable by day and dark at night unless he brings a light.</summary>
public partial class HouseInterior : Node3D
{
    public float W = 4f, D = 4f, H = 3f;
    public float FloorTop;
    public float StepRise;
    public int StepCount;
    public float S = 1f;            // the building scale, so the lining keeps its proportions at any size
    public Aabb Bounds = new(new Vector3(-2, 0, -2), new Vector3(4, 3, 4));   // his model's own box, root space
    // the box every panel of ours must stay inside: his box shrunk by the margin
    float _limX, _limY0, _limY1, _limZ;

    const float Inset = 0.26f;      // inside his wall panels, so none of his dark panels poke through the lining
    const float Thick = 0.06f;      // panel thickness
    const float Head = 2.05f;       // doorway head height
    // the lining opening is his own leaf width plus a hair, not the wider collision gap, so a shut door
    // covers the opening and no sky shows down either side of it
    const float DoorW = VillageBuildings.DoorWidth * 0.83f;

    // CullMode Front: only the inward face of each panel is drawn, so nothing of the lining can ever be
    // seen from outside the house, however his own panels sit.
    static readonly StandardMaterial3D WallMat = new() { AlbedoColor = new Color("b59a7d"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front  };
    static readonly StandardMaterial3D CeilMat = new() { AlbedoColor = new Color("97806a"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front  };
    // the floor is clipped inside the lining walls, so it cannot leak; it stays double-sided so it always
    // reads as wood from above, whichever face the camera happens to catch
    static readonly StandardMaterial3D FloorMat = new() { AlbedoColor = new Color("7a5433"), Roughness = 0.9f };

    // b139: his walls are a shell with gaps under the panels, so from outside a low camera could see the
    // lifted floor as a plank in front of the house. The skirt closes those gaps just inside his footprint
    // in his own dark exterior tone, so what shows through his gaps reads as his wall base, not our floor.
    // our own stone for the doorstep: ours, outside his model, so its colour is ours to choose
    static readonly StandardMaterial3D StepMat = new() { AlbedoColor = new Color("8d8b80"), Roughness = 1f };
    static readonly StandardMaterial3D SkirtMat = new() { AlbedoColor = new Color("2b3630"), Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    MeshInstance3D _floor, _ceil;
    readonly List<MeshInstance3D> _walls = new();
    OmniLight3D _fill;
    Main _game;
    float _timer;

    public override void _Ready()
    {
        const float Margin = 0.05f;
        var centre = Bounds.GetCenter();
        VillageBuildings.Footprints.Add((new Vector2(GlobalPosition.X, GlobalPosition.Z), W * 0.5f, D * 0.5f));
        Position = new Vector3(centre.X, Position.Y, centre.Z);
        _limX = Bounds.Size.X * 0.5f - Margin;
        _limZ = Bounds.Size.Z * 0.5f - Margin;
        _limY0 = Bounds.Position.Y - Position.Y + Margin;
        _limY1 = Bounds.End.Y - Position.Y - Margin;

        float hw = Mathf.Min(W * 0.5f, _limX - 0.02f), hd = Mathf.Min(D * 0.5f, _limZ - 0.02f);
        float inset = Inset * S, thick = Thick * S, head = Head * S, doorW = DoorW * S;

        // the floor must sit above every bit of ground under the house, sampled on the same height field the
        // terrain mesh and the player use, finely enough that no bump between samples can poke through
        bool gen10 = WorldSeedManager.GeneratorVersion >= 10;
        float Ground(float x, float z) => gen10 ? (float)Gen10Terrain.Height(x, z) : TerrainNoise.HeightAtFar(x, z);
        float top = float.MinValue;
        const int N = 8;
        for (int i = 0; i <= N; i++)
            for (int j = 0; j <= N; j++)
            {
                float x = GlobalPosition.X + ((i / (float)N) - 0.5f) * W;
                float z = GlobalPosition.Z + ((j / (float)N) - 0.5f) * D;
                top = Mathf.Max(top, Ground(x, z));
            }
        // as low as the ground under the house allows, but always inside his box
        // his slab lives inside his single Building mesh, so it is measured from that mesh's own triangles
        float slabTop = float.MinValue;
        {
            MeshInstance3D his = null;
            for (Node n = GetParent(); n != null && his == null; n = n.GetParent())
                foreach (var c in n.FindChildren("*", "MeshInstance3D", true, false))
                    if (c is MeshInstance3D mm && mm.Layers == 1u && mm.Name.ToString().Contains("Building")) { his = mm; break; }
            if (his != null)
            {
                var pts = new (float x, float z)[]
                {
                    (GlobalPosition.X, GlobalPosition.Z),
                    (GlobalPosition.X + 0.4f * W, GlobalPosition.Z + 0.4f * D),
                    (GlobalPosition.X + 0.4f * W, GlobalPosition.Z - 0.4f * D),
                    (GlobalPosition.X - 0.4f * W, GlobalPosition.Z + 0.4f * D),
                    (GlobalPosition.X - 0.4f * W, GlobalPosition.Z - 0.4f * D),
                };
                foreach (var pt in pts)
                    if (RayMeshDown(his, new Vector3(pt.x, GlobalPosition.Y + 2.60f, pt.z), 3.20f, out var hp))
                        slabTop = Mathf.Max(slabTop, hp.Y - GlobalPosition.Y);
            }
            GD.Print($"OWSSLBT {GetParent()?.Name} groundTop={(top - GlobalPosition.Y):F3} hisSlabTop={(slabTop == float.MinValue ? -999f : slabTop):F3} hisMesh={(his != null)}");
        }
        // b140: his own floor slab is the surface that was covering ours, so our floor sits on top of it:
        // his slab + 0.01, never below the anti-poke ground rule, and always inside his box
        float groundClear = Mathf.Max(0f, top - GlobalPosition.Y) + 0.01f;
        float slabClear = slabTop == float.MinValue ? float.MinValue : slabTop + 0.01f;
        float lift = Mathf.Clamp(Mathf.Max(slabClear, groundClear), _limY0 + 0.04f, _limY1 - 0.60f);
        GD.Print($"OWSFLT {GetParent()?.Name} slab={(slabTop == float.MinValue ? -999f : slabTop):F3} ground={(top - GlobalPosition.Y):F3} floorTop={lift:F3}");
        float floorTop = lift;
        FloorTop = floorTop;
        float hi = Mathf.Min(Mathf.Clamp(H * 0.62f, 2.0f * S, 2.45f * S), _limY1 - lift - 0.12f);
        float wallTop = hi + lift;
        float bottom = Mathf.Max(-0.30f * S, _limY0 + 0.02f);

        // the floor stops at the lining walls, so it can never show past his footprint as a ledge
        // every panel is built from the clamped half-extents, so it cannot reach outside his box even where
        // his own footprint is smaller than the file's nominal size
        float iw = hw * 2f - inset * 2f, idp = hd * 2f - inset * 2f;
        // the floor's walking surface is at floorTop; its underside is buried under it, so only the top and the
        // side edges are held to his box. Everything else keeps the full margin.
        _floor = Panel("Floor", new Vector3(0, floorTop - 0.05f * S, 0), new Vector3(iw, 0.10f * S, idp), FloorMat, buriedBase: true);
        _ceil = Panel("Ceiling", new Vector3(0, wallTop, 0), new Vector3(iw, thick, idp), CeilMat);

        float wallH = wallTop - bottom;
        float midY = (wallTop + bottom) * 0.5f;
        Wall(new Vector3(0, midY, -hd + inset), new Vector3(iw, wallH, thick));
        Wall(new Vector3(-hw + inset, midY, 0), new Vector3(thick, wallH, idp));
        Wall(new Vector3(hw - inset, midY, 0), new Vector3(thick, wallH, idp));
        float half = doorW * 0.5f;
        float sideW = Mathf.Max(0.05f, hw - inset - half);
        Wall(new Vector3(-(half + sideW * 0.5f), midY, hd - inset), new Vector3(sideW, wallH, thick));
        Wall(new Vector3(half + sideW * 0.5f, midY, hd - inset), new Vector3(sideW, wallH, thick));
        if (wallTop > head + 0.05f)
            Wall(new Vector3(0, (head + wallTop) * 0.5f, hd - inset), new Vector3(doorW, wallTop - head, thick));

        // the skirt closes the gap between his wall panels and the ground from the outside, in his own dark
        // exterior tone, so a lifted floor can never read as a plank in front of the house
        float sy0 = bottom, sy1 = floorTop, sh = Mathf.Max(0.02f, sy1 - sy0), smid = (sy0 + sy1) * 0.5f;
        float so = 0.02f * S, st = Mathf.Max(0.02f, thick * 0.5f);
        Panel("Skirt", new Vector3(0, smid, -hd + so), new Vector3(iw + so * 2f, sh, st), SkirtMat);
        Panel("Skirt", new Vector3(-hw + so, smid, 0), new Vector3(st, sh, idp + so * 2f), SkirtMat);
        Panel("Skirt", new Vector3(hw - so, smid, 0), new Vector3(st, sh, idp + so * 2f), SkirtMat);
        float sw = Mathf.Max(0.02f, hw - half - so);
        Panel("Skirt", new Vector3(-(half + sw * 0.5f), smid, hd - so), new Vector3(sw, sh, st), SkirtMat);
        Panel("Skirt", new Vector3(half + sw * 0.5f, smid, hd - so), new Vector3(sw, sh, st), SkirtMat);

        // a thin collision box under the floor, so he walks on the floor itself and never on the terrain below it
        var floorBody = new StaticBody3D { Name = "FloorBody", CollisionLayer = 1, CollisionMask = 0 };
        floorBody.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(iw, 0.20f * S, idp) },
            Position = new Vector3(0, floorTop - 0.10f * S, 0),
        });
        AddChild(floorBody);

        // b140: the floor now sits on his slab, which leaves a rise of 0.25-0.36 m at the door. Two half steps
        // keep each rise inside what the player has actually been proven to climb (0.20 m), the lower step sits
        // on the ground at the door, and both are wider than the opening so they meet the doorway sides.
        {
            var doorOut = ToGlobal(new Vector3(0, 0, hd + 0.30f * S));
            float gDoor = Ground(doorOut.X, doorOut.Z) - GlobalPosition.Y;
            float rise = floorTop - gDoor;
            // each step is kept to 0.12 m, inside anything this character has been shown to climb
            int nStep = rise > 0.03f ? Mathf.Clamp(Mathf.CeilToInt(rise / 0.12f), 2, 8) : 0;
            StepRise = rise; StepCount = nStep;
            if (nStep > 0)
            {
                float stepH = rise / nStep, depth = 0.32f * S, wide = doorW + 0.30f * S;
                float bottomRel = gDoor - 0.20f;
                for (int i = 1; i <= nStep; i++)
                {
                    float topRel = i == nStep ? floorTop - 0.010f : gDoor + stepH * i;
                    // the top step is also the threshold slab: it runs back through his wall to the lining floor,
                    // so the doorway has no gap at floor level
                    float zNear = i == nStep ? hd - 0.95f * S : hd + (nStep - i) * depth;
                    float zFar = i == nStep ? hd + depth : zNear + depth;
                    if (i == nStep) wide += 0.45f * S;      // the threshold slab runs under the floor edge
                    var sz = new Vector3(wide, topRel - bottomRel, zFar - zNear);
                    var ctr = new Vector3(0, (topRel + bottomRel) * 0.5f, (zNear + zFar) * 0.5f);
                    var mi = new MeshInstance3D
                    {
                        Name = "Doorstep",
                        Mesh = new BoxMesh { Size = sz, Material = StepMat },
                        Layers = 1u,
                        Position = ctr,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                    };
                    AddChild(mi);
                    GD.Print($"OWSVSTEP {GetParent()?.Name} step {i}/{nStep} top={topRel:F3} z=[{zNear:F2},{zFar:F2}] wide={wide:F2}");
                }
                // the steps are what he sees; the surface he walks up is one ramp under them, because a
                // CharacterBody3D capsule cannot climb a vertical riser of any real height
                float run = Mathf.Max(nStep * depth, rise / Mathf.Tan(Mathf.DegToRad(28f)));
                float ang = Mathf.Atan2(rise, run);
                float slabLen = Mathf.Sqrt(run * run + rise * rise) + 0.10f;
                var rbody = new StaticBody3D { Name = "DoorstepRamp", CollisionLayer = 1, CollisionMask = 0 };
                var shape = new BoxShape3D { Size = new Vector3(wide, 0.18f, slabLen) };
                var rc = new CollisionShape3D
                {
                    Shape = shape,
                    Transform = new Transform3D(new Basis(Vector3.Right, ang), new Vector3(0, (floorTop + gDoor) * 0.5f - 0.09f, hd + run * 0.5f)),
                };
                rbody.AddChild(rc);
                AddChild(rbody);
                // one threshold quad across the doorway at the floor top, overlapping 0.05 m onto the lining
                // floor on one side and onto the top step on the other, so no slit can survive between them
                {
                    var qsz = new Vector3(doorW + 0.10f, 0.06f, 0.50f);
                    var qpos = new Vector3(0, floorTop - 0.03f, hd - 0.18f);
                    AddChild(new MeshInstance3D
                    {
                        Name = "ThresholdQuad",
                        Mesh = new BoxMesh { Size = qsz, Material = StepMat },
                        Layers = 1u | (1u << 1),
                        Position = qpos,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                    GD.Print($"OWSVSTEP {GetParent()?.Name} thresholdQuad z=[{(qpos.Z - qsz.Z * 0.5f):F2},{(qpos.Z + qsz.Z * 0.5f):F2}] top={(qpos.Y + qsz.Y * 0.5f):F3}");
                }
                GD.Print($"OWSVSTEP {GetParent()?.Name} rise={rise:F3} steps={nStep} each={stepH:F3} ground={gDoor:F3} rampRun={run:F3} rampDeg={(ang * 180f / Mathf.Pi):F1}");
            }
            else GD.Print($"OWSVSTEP {GetParent()?.Name} rise={rise:F3} steps=0 (no rise to take)");
        }
        {
            float gMax = float.MinValue;
            for (int i = 0; i <= 8; i++)
                for (int j = 0; j <= 8; j++)
                    gMax = Mathf.Max(gMax, Ground(GlobalPosition.X + ((i / 8f) - 0.5f) * W, GlobalPosition.Z + ((j / 8f) - 0.5f) * D));
            var fw = _floor.ToGlobal(_floor.Position);
            GD.Print($"OWSFLR {GetParent()?.Name} floorTop={floorTop:F3} groundMax={gMax:F3} floorWorldY={fw.Y:F3} base={GlobalPosition.Y:F3} clear={(floorTop - (gMax - GlobalPosition.Y)):F3} visible={_floor.Visible} layers={_floor.Layers} fillY={Mathf.Min(1.7f * S, wallTop - 0.35f * S):F2}");
        }

        _fill = new OmniLight3D
        {
            Name = "Fill", Position = new Vector3(0, Mathf.Min(1.7f * S, wallTop - 0.35f * S), 0),
            LightColor = new Color("ffe9cf"), OmniRange = Mathf.Max(W, D) * 1.35f, OmniAttenuation = 0.9f,
            LightEnergy = 0.85f, ShadowEnabled = false, Visible = true,
        };
        _fill.LightCullMask = 1u << 1;   // indoor light only: it can never light his meshes or his exterior faces
        AddChild(_fill);
        UpdateFill();
        CallDeferred(nameof(Dump));
    }


    /// <summary>Highest hit of a downward ray against a mesh's own triangles, no physics body needed: his models
    /// carry no collision under the room, so a physics raycast cannot see them.</summary>
    public static bool RayMeshDown(MeshInstance3D mi, Vector3 worldFrom, float maxDrop, out Vector3 hit)
    {
        hit = Vector3.Zero;
        if (mi?.Mesh == null) return false;
        var inv = mi.GlobalTransform.AffineInverse();
        var o = inv * worldFrom;
        var d = (inv.Basis * new Vector3(0, -1, 0)).Normalized();
        float best = float.MaxValue; bool any = false;
        for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
        {
            var arr = mi.Mesh.SurfaceGetArrays(si);
            if (arr == null || arr.Count == 0) continue;
            var vs = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            if (vs == null) continue;
            var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            bool hasIdx = idx != null && idx.Length > 0;
            int n = hasIdx ? idx.Length : vs.Length;
            for (int i = 0; i + 2 < n; i += 3)
            {
                Vector3 a = vs[hasIdx ? idx[i] : i];
                Vector3 b = vs[hasIdx ? idx[i + 1] : i + 1];
                Vector3 c = vs[hasIdx ? idx[i + 2] : i + 2];
                var e1 = b - a; var e2 = c - a;
                var pv = d.Cross(e2);
                float det = e1.Dot(pv);
                if (Mathf.Abs(det) < 1e-7f) continue;
                float invDet = 1f / det;
                var tv = o - a;
                float u = tv.Dot(pv) * invDet;
                if (u < -1e-4f || u > 1.0001f) continue;
                var qv = tv.Cross(e1);
                float vv = d.Dot(qv) * invDet;
                if (vv < -1e-4f || u + vv > 1.0001f) continue;
                float tt = e2.Dot(qv) * invDet;
                if (tt > 1e-4f && tt < best) { best = tt; any = true; }
            }
        }
        if (!any) return false;
        hit = mi.GlobalTransform * (o + d * best);
        return (worldFrom.Y - hit.Y) <= maxDrop + 0.001f;
    }

    /// <summary>Nearest hit of an arbitrary ray against a mesh's own triangles, with the triangle's normal.</summary>
    public static bool RayMeshAny(MeshInstance3D mi, Vector3 worldFrom, Vector3 worldDir, float maxDist, out Vector3 hit, out Vector3 normal)
    {
        hit = Vector3.Zero; normal = Vector3.Up;
        if (mi?.Mesh == null) return false;
        var inv = mi.GlobalTransform.AffineInverse();
        var o = inv * worldFrom;
        var d = (inv.Basis * worldDir).Normalized();
        float best = float.MaxValue; Vector3 bestN = Vector3.Up; bool any = false;
        for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
        {
            var arr = mi.Mesh.SurfaceGetArrays(si);
            if (arr == null || arr.Count == 0) continue;
            var vs = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            if (vs == null) continue;
            var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            bool hasIdx = idx != null && idx.Length > 0;
            int n = hasIdx ? idx.Length : vs.Length;
            for (int i = 0; i + 2 < n; i += 3)
            {
                Vector3 a = vs[hasIdx ? idx[i] : i];
                Vector3 b = vs[hasIdx ? idx[i + 1] : i + 1];
                Vector3 c = vs[hasIdx ? idx[i + 2] : i + 2];
                var e1 = b - a; var e2 = c - a;
                var pv = d.Cross(e2);
                float det = e1.Dot(pv);
                if (Mathf.Abs(det) < 1e-7f) continue;
                float invDet = 1f / det;
                var tv = o - a;
                float u = tv.Dot(pv) * invDet;
                if (u < -1e-4f || u > 1.0001f) continue;
                var qv = tv.Cross(e1);
                float vv = d.Dot(qv) * invDet;
                if (vv < -1e-4f || u + vv > 1.0001f) continue;
                float tt = e2.Dot(qv) * invDet;
                if (tt > 1e-4f && tt < best) { best = tt; any = true; bestN = e1.Cross(e2).Normalized(); }
            }
        }
        if (!any || best > maxDist) return false;
        hit = mi.GlobalTransform * (o + d * best);
        normal = (mi.GlobalTransform.Basis * bestN).Normalized();
        return true;
    }

    MeshInstance3D Panel(string name, Vector3 centre, Vector3 size, StandardMaterial3D mat, bool buriedBase = false)
    {
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size, Material = mat },
            // layer 1 so his own first-person camera (CullMask=1) still draws it, plus layer 2 which is the
            // only layer the interior fill light carries, so the light can never reach his meshes
            Layers = 1u | (1u << 1),
            Position = centre,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mi);
        AssertInside(mi, centre, size, buriedBase);
        return mi;
    }

    /// <summary>Every panel must sit inside his model's box shrunk by the margin. This is a build-time rule,
    /// not a habit: it prints a table line for each panel and a loud failure for any panel that breaks it.</summary>
    void AssertInside(MeshInstance3D mi, Vector3 centre, Vector3 size, bool buriedBase = false)
    {
        float x0 = centre.X - size.X * 0.5f, x1 = centre.X + size.X * 0.5f;
        float z0 = centre.Z - size.Z * 0.5f, z1 = centre.Z + size.Z * 0.5f;
        float y0 = centre.Y - size.Y * 0.5f, y1 = centre.Y + size.Y * 0.5f;
        float mx = Mathf.Max(Mathf.Max(-x0, x1), Mathf.Max(-z0, z1));      // worst horizontal reach
        float y0limit = buriedBase ? _limY0 - 0.30f : _limY0;   // a buried underside is not visible from outside
        bool ok = x0 >= -_limX && x1 <= _limX && z0 >= -_limZ && z1 <= _limZ && y0 >= y0limit && y1 <= _limY1;
        GD.Print($"OWSLINCHK {mi.Name} x=[{x0:F2},{x1:F2}] y=[{y0:F2},{y1:F2}] z=[{z0:F2},{z1:F2}] limits x+-{_limX:F2} z+-{_limZ:F2} y[{_limY0:F2},{_limY1:F2}] {(ok ? "OK" : "OUTSIDE")}");
        if (!ok) GD.PushError($"OWSLINCHK FAIL {mi.Name} in {GetParent()?.Name} reaches {mx:F2} m, limit {Mathf.Min(_limX, _limZ):F2} m");
    }

    void Wall(Vector3 centre, Vector3 size) => _walls.Add(Panel("Wall", centre, size, WallMat));

    public override void _Process(double delta)
    {
        _timer -= (float)delta;
        if (_timer > 0f) return;
        _timer = 0.25f;
        UpdateFill();
    }

    /// <summary>Diagnostic: with --owsdump, print the world AABB of every lining panel next to his model's,
    /// so a panel standing outside his building is named rather than guessed at.</summary>
    void Dump()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsdump") < 0) return;
        var root = GetParent();
        var model = root?.GetChildren().OfType<Node3D>().FirstOrDefault(n => n != this && n.Name != "Solid" && n.Name != "DoorDrive");
        var mb = new Aabb(); bool any = false;
        if (model != null)
            foreach (var mi in model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            { if (mi.Mesh == null) continue; var a = mi.GlobalTransform * mi.GetAabb(); mb = any ? mb.Merge(a) : a; any = true; }
        GD.Print($"OWSLIN house={root?.Name} modelPos={(model != null ? model.GlobalPosition.ToString() : "?")} modelAABB={(any ? mb.ToString() : "none")}");
        foreach (var mi in FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        { if (mi.Mesh == null) continue; var a = mi.GlobalTransform * mi.GetAabb(); GD.Print($"OWSLIN {mi.Name} aabb={a}"); }
    }

    void UpdateFill()
    {
        _game ??= GetTree()?.Root?.FindChild("Main", true, false) as Main;
        if (_fill == null) return;
        double minutes = _game?.GameMinutes ?? 720d;
        float m = (float)(minutes % 1440d);
        bool day = m >= 390f && m <= 1080f;
        // b143: he asked for a dim warm light after dark, a touch of darkness rather than a lit room.
        // The same light stays on all night at low energy, warm, with a shorter reach so it reads as
        // a lamp inside the room and never spills out of the windows.
        _fill.Visible = true;
        if (day)
        {
            _fill.LightEnergy = 0.85f;
            _fill.LightColor = new Color("ffe9cf");
            _fill.OmniRange = Mathf.Max(W, D) * 1.35f;
        }
        else
        {
            _fill.LightEnergy = 0.34f;
            _fill.LightColor = new Color("ffbb7d");
            _fill.OmniRange = Mathf.Max(W, D) * 0.85f;
        }
    }
}
