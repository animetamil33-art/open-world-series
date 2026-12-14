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
        return root;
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
