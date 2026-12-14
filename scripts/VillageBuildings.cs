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
        HeroModels.Ground(model, info);

        float w = info.Size.X, d = info.Size.Z, h = info.Size.Y;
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
        root.AddChild(new HouseInterior { Name = "Lining", W = w, D = d, H = h });
    }

    /// <summary>Walls stop him, the doorway lets him through, and the solid pieces (well, stall, tower, mill tower)
    /// stop him at their footprint so he can neither walk through them nor stand inside them.</summary>
    static void AddCollision(Node3D root, string file, float w, float d, float h)
    {
        var body = new StaticBody3D { Name = "Solid", CollisionLayer = 1, CollisionMask = 0 };
        const float t = 0.32f;                 // wall thickness
        float hw = w * 0.5f, hd = d * 0.5f;
        void Box(Vector3 centre, Vector3 size) =>
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = centre });

        if (HasDoor(file))
        {
            Box(new Vector3(0, h * 0.5f, -hd), new Vector3(w, h, t));                 // back wall
            Box(new Vector3(-hw, h * 0.5f, 0), new Vector3(t, h, d));                 // left wall
            Box(new Vector3(hw, h * 0.5f, 0), new Vector3(t, h, d));                  // right wall
            float half = DoorWidth * 0.5f;
            float side = Mathf.Max(0.05f, (w * 0.5f - half) * 0.5f);
            Box(new Vector3(-(half + side), h * 0.5f, hd), new Vector3(side * 2f, h, t));   // front, left of the door
            Box(new Vector3(half + side, h * 0.5f, hd), new Vector3(side * 2f, h, t));      // front, right of the door
            float lintel = Mathf.Max(0.2f, h - 2.4f);
            Box(new Vector3(0, 2.4f + lintel * 0.5f, hd), new Vector3(DoorWidth, lintel, t)); // above the doorway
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

    const float Inset = 0.26f;      // inside his wall panels, so none of his dark panels poke through the lining
    const float Thick = 0.06f;      // panel thickness
    const float Head = 2.05f;       // doorway head height
    const float DoorW = VillageBuildings.DoorWidth;

    // CullMode Front: only the inward face of each panel is drawn, so nothing of the lining can ever be
    // seen from outside the house, however his own panels sit.
    static readonly StandardMaterial3D WallMat = new() { AlbedoColor = new Color("b59a7d"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front };
    static readonly StandardMaterial3D CeilMat = new() { AlbedoColor = new Color("97806a"), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Front };
    static readonly StandardMaterial3D FloorMat = new() { AlbedoColor = new Color("7a5433"), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Front };

    MeshInstance3D _floor, _ceil;
    readonly List<MeshInstance3D> _walls = new();
    OmniLight3D _fill;
    Main _game;
    float _timer;

    public override void _Ready()
    {
        float hw = W * 0.5f, hd = D * 0.5f;
        float hi = Mathf.Clamp(H * 0.62f, 2.0f, 2.45f);

        float top = float.MinValue;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 4; j++)
            {
                float x = GlobalPosition.X + ((i / 4f) - 0.5f) * W;
                float z = GlobalPosition.Z + ((j / 4f) - 0.5f) * D;
                top = Mathf.Max(top, TerrainNoise.HeightAtFar(x, z));
            }
        float lift = Mathf.Max(0f, top - GlobalPosition.Y) + 0.02f;
        float floorTop = lift;
        FloorTop = floorTop;
        float wallTop = hi + lift;
        float bottom = -0.30f;

        // the floor stops at the lining walls, so it can never show past his footprint as a ledge
        _floor = Panel("Floor", new Vector3(0, floorTop - 0.10f, 0), new Vector3(W - Inset * 2f, 0.20f, D - Inset * 2f), FloorMat);
        _ceil = Panel("Ceiling", new Vector3(0, wallTop, 0), new Vector3(W - Inset * 2f, Thick, D - Inset * 2f), CeilMat);

        float wallH = wallTop - bottom;
        float midY = (wallTop + bottom) * 0.5f;
        Wall(new Vector3(0, midY, -hd + Inset), new Vector3(W - Inset * 2f, wallH, Thick));
        Wall(new Vector3(-hw + Inset, midY, 0), new Vector3(Thick, wallH, D - Inset * 2f));
        Wall(new Vector3(hw - Inset, midY, 0), new Vector3(Thick, wallH, D - Inset * 2f));
        float half = DoorW * 0.5f;
        float sideW = Mathf.Max(0.05f, hw - Inset - half);
        Wall(new Vector3(-(half + sideW * 0.5f), midY, hd - Inset), new Vector3(sideW, wallH, Thick));
        Wall(new Vector3(half + sideW * 0.5f, midY, hd - Inset), new Vector3(sideW, wallH, Thick));
        if (wallTop > Head + 0.05f)
            Wall(new Vector3(0, (Head + wallTop) * 0.5f, hd - Inset), new Vector3(DoorW, wallTop - Head, Thick));

        _fill = new OmniLight3D
        {
            Name = "Fill", Position = new Vector3(0, Mathf.Min(1.7f, wallTop - 0.35f), 0),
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
            Layers = 1u << 1,   // lining lives on layer 2, so the fill light can be told to touch it only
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
