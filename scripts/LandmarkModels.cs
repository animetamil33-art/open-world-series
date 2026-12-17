using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>Three buildings the pack does not have, built to the pack's family: the same metre scale, the same texture
/// set, surfaces laid out the same way so the wall and window treatment carries over. A temple with a tiered gopuram,
/// a tea shop that fits between two bigger buildings, and a petrol bunk with its canopy.</summary>
public static class LandmarkModels
{
    private static Texture2D _cream, _brick, _yellow, _blue, _dark;

    private static void LoadTextures()
    {
        _cream ??= GD.Load<Texture2D>("res://assets/pack/building_pack_cream.jpg");
        _brick ??= GD.Load<Texture2D>("res://assets/pack/building_pack_brick.jpg");
        _yellow ??= GD.Load<Texture2D>("res://assets/pack/building_pack_yellow.jpg");
        _blue ??= GD.Load<Texture2D>("res://assets/pack/building_pack_blue.jpg");
    }

    /// <summary>One box of the model, textured with one of the pack's own maps, tiled by its real size so the texture
    /// does not stretch across a long wall.</summary>
    private static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 at, Texture2D tex, Color tint)
    {
        var mesh = new BoxMesh { Size = size };
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            AlbedoColor = tint,
            Roughness = 0.92f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            Uv1Scale = new Vector3(Mathf.Max(1f, size.X / 6f), Mathf.Max(1f, size.Y / 6f), 1f),
        };
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = at + new Vector3(0f, size.Y * 0.5f, 0f) };
        parent.AddChild(mi);
        return mi;
    }

    private static MeshInstance3D Flat(Node3D parent, Vector3 size, Vector3 at, Color colour, bool emissive = false)
    {
        var mesh = new BoxMesh { Size = size };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = colour,
            Roughness = 0.8f,
            EmissionEnabled = emissive,
            Emission = emissive ? colour : Colors.Black,
            EmissionEnergyMultiplier = emissive ? 0.5f : 0f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = at + new Vector3(0f, size.Y * 0.5f, 0f) };
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>A temple: plinth, sanctum, a doorway, and a gopuram of five tapering tiers with a kalasam on top.</summary>
    public static Node3D Temple(Vector3 at, float yaw)
    {
        LoadTextures();
        var root = new Node3D { Name = "Temple", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        // the compound floor: paving under the whole plot, so the temple does not stand on bare ground
        Flat(root, new Vector3(17f, 0.16f, 17f), new Vector3(0f, -0.02f, 0f), new Color(0.60f, 0.585f, 0.55f));
        Box(root, new Vector3(14f, 1.1f, 14f), new Vector3(0f, 0.14f, 0f), _brick, new Color(0.95f, 0.9f, 0.85f));
        Box(root, new Vector3(9f, 4.4f, 9f), new Vector3(0f, 1.24f, 0f), _cream, new Color(1f, 0.96f, 0.88f));
        // the doorway, dark and recessed into the front face
        Flat(root, new Vector3(2.4f, 3.1f, 0.35f), new Vector3(0f, 1.3f, 4.55f), new Color(0.09f, 0.07f, 0.06f));
        // five tiers, each smaller than the one below, which is what makes a gopuram read
        float y = 5.65f;
        float w = 8.4f;
        for (int t = 0; t < 5; t++)
        {
            Box(root, new Vector3(w, 2.3f, w), new Vector3(0f, y, 0f), _cream, new Color(1f, 0.93f, 0.8f));
            // the lip of each tier, standing proud of the one above it
            Box(root, new Vector3(w + 0.7f, 0.35f, w + 0.7f), new Vector3(0f, y + 2.3f, 0f), _brick, new Color(0.9f, 0.82f, 0.74f));
            y += 2.65f;
            w -= 1.25f;
        }
        // the barrel roof and the kalasam finial
        Box(root, new Vector3(w + 0.4f, 1.6f, w - 0.4f), new Vector3(0f, y, 0f), _brick, new Color(0.88f, 0.8f, 0.72f));
        var finial = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.9f, Height = 2.2f, RadialSegments = 10, Rings = 3 };
        root.AddChild(new MeshInstance3D
        {
            Mesh = finial,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.68f, 0.25f), Metallic = 0.75f, Roughness = 0.35f },
            Position = new Vector3(0f, y + 1.6f + 1.1f, 0f),
        });
        // a low wall round the compound, so it sits in a plot rather than on bare ground
        Box(root, new Vector3(14f, 1.0f, 0.5f), new Vector3(0f, 0.14f, -6.8f), _brick, new Color(0.9f, 0.84f, 0.76f));
        Box(root, new Vector3(0.5f, 1.0f, 13.6f), new Vector3(-6.8f, 0.14f, 0f), _brick, new Color(0.9f, 0.84f, 0.76f));
        Box(root, new Vector3(0.5f, 1.0f, 13.6f), new Vector3(6.8f, 0.14f, 0f), _brick, new Color(0.9f, 0.84f, 0.76f));
        GD.Print($"OWSLANDMARK temple at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }

    /// <summary>A tea shop: one small room, an open front with a counter, a projecting awning and a signboard.</summary>
    public static Node3D TeaShop(Vector3 at, float yaw)
    {
        LoadTextures();
        var root = new Node3D { Name = "TeaShop", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        Box(root, new Vector3(6.4f, 3.3f, 5.2f), new Vector3(0f, 0f, 0f), _yellow, new Color(1f, 0.95f, 0.85f));
        // the open front: a dark room behind a counter, so it reads as somewhere you can buy something
        Flat(root, new Vector3(4.2f, 2.3f, 0.3f), new Vector3(0f, 0.35f, 2.65f), new Color(0.10f, 0.08f, 0.07f));
        Flat(root, new Vector3(4.6f, 0.95f, 0.5f), new Vector3(0f, 0f, 2.75f), new Color(0.42f, 0.30f, 0.18f));
        // awning over the front, on two posts
        Flat(root, new Vector3(5.2f, 0.18f, 1.9f), new Vector3(0f, 3.15f, 3.4f), new Color(0.62f, 0.16f, 0.14f));
        Flat(root, new Vector3(0.14f, 3.15f, 0.14f), new Vector3(-2.3f, 0f, 4.2f), new Color(0.30f, 0.30f, 0.32f));
        Flat(root, new Vector3(0.14f, 3.15f, 0.14f), new Vector3(2.3f, 0f, 4.2f), new Color(0.30f, 0.30f, 0.32f));
        // signboard
        Flat(root, new Vector3(4.4f, 0.7f, 0.12f), new Vector3(0f, 3.4f, 2.72f), new Color(0.95f, 0.88f, 0.55f));
        // two benches under the awning
        Flat(root, new Vector3(2.2f, 0.1f, 0.5f), new Vector3(-1.2f, 0.5f, 3.9f), new Color(0.36f, 0.26f, 0.17f));
        Flat(root, new Vector3(2.2f, 0.1f, 0.5f), new Vector3(1.6f, 0.5f, 3.9f), new Color(0.36f, 0.26f, 0.17f));
        GD.Print($"OWSLANDMARK teashop at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }

    /// <summary>A petrol bunk: a canopy on four columns, a kiosk under it and two pumps.</summary>
    public static Node3D PetrolBunk(Vector3 at, float yaw)
    {
        LoadTextures();
        var root = new Node3D { Name = "PetrolBunk", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        Flat(root, new Vector3(18f, 0.35f, 12f), new Vector3(0f, 0f, 0f), new Color(0.55f, 0.56f, 0.58f));
        foreach (float sx in new[] { -7.5f, 7.5f })
            foreach (float sz in new[] { -4.5f, 4.5f })
                Flat(root, new Vector3(0.45f, 5.2f, 0.45f), new Vector3(sx, 0.35f, sz), new Color(0.78f, 0.78f, 0.80f));
        Flat(root, new Vector3(19f, 0.9f, 13f), new Vector3(0f, 5.55f, 0f), new Color(0.90f, 0.90f, 0.92f));
        Flat(root, new Vector3(19f, 0.28f, 13f), new Vector3(0f, 6.45f, 0f), new Color(0.16f, 0.35f, 0.55f));
        Box(root, new Vector3(4.2f, 3.0f, 3.2f), new Vector3(-6.0f, 0.35f, -3.2f), _cream, new Color(1f, 0.97f, 0.92f));
        Flat(root, new Vector3(1.6f, 0.9f, 0.1f), new Vector3(-6.0f, 1.9f, -1.55f), new Color(0.12f, 0.14f, 0.16f));
        foreach (float sx in new[] { 1.5f, 5.0f })
        {
            Flat(root, new Vector3(0.9f, 1.7f, 0.6f), new Vector3(sx, 0.35f, 0.5f), new Color(0.88f, 0.86f, 0.82f));
            Flat(root, new Vector3(0.95f, 0.5f, 0.65f), new Vector3(sx, 2.05f, 0.5f), new Color(0.72f, 0.14f, 0.12f));
        }
        GD.Print($"OWSLANDMARK bunk at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }
}
