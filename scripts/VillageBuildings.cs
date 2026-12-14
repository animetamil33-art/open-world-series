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
    public const string Dir = "res://assets/village/";
    public static readonly string[] All = { "cottage", "family_house", "inn", "bakery", "blacksmith", "market_stall", "well", "watchtower", "windmill" };
    public static readonly string[] Homes = { "cottage", "family_house" };
    public static readonly string[] Specials = { "inn", "bakery", "blacksmith" };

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
        if (HasDoor(file)) AddLining(root, w, d, h);
        return root;
    }

    // b139: his houses are open shells, so the inside shows the sky and the ground between the wall panels.
    // This lines the inside with flat panels in a warm plaster tone, closing the four sides and the ceiling,
    // with a real wooden floor above the highest ground under the house and a soft daylight fill. His meshes
    // and his vertex colours are not touched: this lining is our geometry, so its colour is ours to choose.
    static void AddLining(Node3D root, float w, float d, float h)
    {
        // --owsnolining builds the same village at the same scale with no interior at all, so the outside
        // frame can be compared against a build that has nothing of ours in it.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--owsnolining") >= 0) return;
        // the lining sits where his model sits: his model is offset so its own centre lands on the root,
        // and that offset has to be carried, or at 1.35 the lining would stand off his walls
        var lining = new HouseInterior { Name = "Lining", W = w, D = d, H = h, S = BuildScale };
        if (root.GetChildren().OfType<Node3D>().FirstOrDefault() is Node3D modelNode) lining.Position = modelNode.Position;
        root.AddChild(lining);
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
    public float S = 1f;            // the building scale, so the lining keeps its proportions at any size

    const float Inset = 0.26f;      // inside his wall panels, so none of his dark panels poke through the lining
    const float Thick = 0.06f;      // panel thickness
    const float Head = 2.05f;       // doorway head height
    const float DoorW = VillageBuildings.DoorWidth;

    // CullMode Front: only the inward face of each panel is drawn, so nothing of the lining can ever be
    // seen from outside the house, however his own panels sit.
    static readonly StandardMaterial3D WallMat = new() { AlbedoColor = new Color("b59a7d"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front };
    static readonly StandardMaterial3D CeilMat = new() { AlbedoColor = new Color("97806a"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front };
    // the floor is clipped inside the lining walls, so it cannot leak; it stays double-sided so it always
    // reads as wood from above, whichever face the camera happens to catch
    static readonly StandardMaterial3D FloorMat = new() { AlbedoColor = new Color("7a5433"), Roughness = 0.9f };

    // b139: his walls are a shell with gaps under the panels, so from outside a low camera could see the
    // lifted floor as a plank in front of the house. The skirt closes those gaps just inside his footprint
    // in his own dark exterior tone, so what shows through his gaps reads as his wall base, not our floor.
    static readonly StandardMaterial3D SkirtMat = new() { AlbedoColor = new Color("2b3630"), Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    MeshInstance3D _floor, _ceil;
    readonly List<MeshInstance3D> _walls = new();
    OmniLight3D _fill;
    Main _game;
    float _timer;

    public override void _Ready()
    {
        float hw = W * 0.5f, hd = D * 0.5f;
        float inset = Inset * S, thick = Thick * S, head = Head * S, doorW = DoorW * S;
        float hi = Mathf.Clamp(H * 0.62f, 2.0f * S, 2.45f * S);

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
        float lift = Mathf.Max(0f, top - GlobalPosition.Y) + 0.06f * S;
        float floorTop = lift;
        FloorTop = floorTop;
        float wallTop = hi + lift;
        float bottom = -0.30f * S;

        // the floor stops at the lining walls, so it can never show past his footprint as a ledge
        _floor = Panel("Floor", new Vector3(0, floorTop - 0.10f * S, 0), new Vector3(W - inset * 2f, 0.20f * S, D - inset * 2f), FloorMat);
        _ceil = Panel("Ceiling", new Vector3(0, wallTop, 0), new Vector3(W - inset * 2f, thick, D - inset * 2f), CeilMat);

        float wallH = wallTop - bottom;
        float midY = (wallTop + bottom) * 0.5f;
        Wall(new Vector3(0, midY, -hd + inset), new Vector3(W - inset * 2f, wallH, thick));
        Wall(new Vector3(-hw + inset, midY, 0), new Vector3(thick, wallH, D - inset * 2f));
        Wall(new Vector3(hw - inset, midY, 0), new Vector3(thick, wallH, D - inset * 2f));
        float half = doorW * 0.5f;
        float sideW = Mathf.Max(0.05f, hw - inset - half);
        Wall(new Vector3(-(half + sideW * 0.5f), midY, hd - inset), new Vector3(sideW, wallH, thick));
        Wall(new Vector3(half + sideW * 0.5f, midY, hd - inset), new Vector3(sideW, wallH, thick));
        if (wallTop > head + 0.05f)
            Wall(new Vector3(0, (head + wallTop) * 0.5f, hd - inset), new Vector3(doorW, wallTop - head, thick));

        // the skirt: ground up to the floor edge, on all four sides, with the doorway left open
        float sy0 = -0.30f * S, sy1 = floorTop, sh = Mathf.Max(0.02f, sy1 - sy0), smid = (sy0 + sy1) * 0.5f;
        float so = 0.02f * S, st = Mathf.Max(0.02f, thick * 0.5f);
        Panel("Skirt", new Vector3(0, smid, -hd + so), new Vector3(W - so * 2f, sh, st), SkirtMat);
        Panel("Skirt", new Vector3(-hw + so, smid, 0), new Vector3(st, sh, D - so * 2f), SkirtMat);
        Panel("Skirt", new Vector3(hw - so, smid, 0), new Vector3(st, sh, D - so * 2f), SkirtMat);
        float sw = Mathf.Max(0.02f, hw - half - so);
        Panel("Skirt", new Vector3(-(half + sw * 0.5f), smid, hd - so), new Vector3(sw, sh, st), SkirtMat);
        Panel("Skirt", new Vector3(half + sw * 0.5f, smid, hd - so), new Vector3(sw, sh, st), SkirtMat);

        _fill = new OmniLight3D
        {
            Name = "Fill", Position = new Vector3(0, Mathf.Min(1.7f * S, wallTop - 0.35f * S), 0),
            LightColor = new Color("ffe9cf"), OmniRange = Mathf.Max(W, D) * 1.35f, OmniAttenuation = 0.9f,
            LightEnergy = 0.85f, ShadowEnabled = false, Visible = true,
        };
        _fill.LightCullMask = 1u << 1;   // indoor light only: it can never light his meshes or his exterior faces
        AddChild(_fill);
        UpdateFill();
    }

    MeshInstance3D Panel(string name, Vector3 centre, Vector3 size, StandardMaterial3D mat)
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
        return mi;
    }

    void Wall(Vector3 centre, Vector3 size) => _walls.Add(Panel("Wall", centre, size, WallMat));

    public override void _Process(double delta)
    {
        _timer -= (float)delta;
        if (_timer > 0f) return;
        _timer = 0.25f;
        UpdateFill();
    }

    void UpdateFill()
    {
        _game ??= GetTree()?.Root?.FindChild("Main", true, false) as Main;
        if (_fill == null) return;
        double minutes = _game?.GameMinutes ?? 720d;
        float m = (float)(minutes % 1440d);
        _fill.Visible = m >= 390f && m <= 1080f;      // daylight only
    }
}
