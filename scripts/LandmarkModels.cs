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
        var stone = new Color(1f, 0.95f, 0.86f);
        var stoneWarm = new Color(0.98f, 0.90f, 0.78f);
        var trim = new Color(0.86f, 0.78f, 0.68f);
        var dark = new Color(0.09f, 0.07f, 0.06f);
        // the compound floor: paving under the whole plot, so the temple does not stand on bare ground
        Flat(root, new Vector3(17f, 0.16f, 17f), new Vector3(0f, -0.02f, 0f), new Color(0.60f, 0.585f, 0.55f));
        // plinth, with a moulding band along the top of it
        Box(root, new Vector3(14f, 1.1f, 14f), new Vector3(0f, 0.14f, 0f), _brick, new Color(0.95f, 0.9f, 0.85f));
        Box(root, new Vector3(14.4f, 0.22f, 14.4f), new Vector3(0f, 1.24f, 0f), _brick, trim);
        // the sanctum, with pilasters round it and a niche on each face
        float sy = 1.46f, sw = 9f, sh = 4.2f;
        Box(root, new Vector3(sw, sh, sw), new Vector3(0f, sy, 0f), _cream, stone);
        Pilasters(root, sy, sw, sh, 1.15f, 0.26f, 0.16f, trim, false);
        // the doorway on the front face: jambs, a lintel, a threshold, two leaves and a dark recess
        Flat(root, new Vector3(2.5f, 3.2f, 0.30f), new Vector3(0f, sy, sw * 0.5f + 0.02f), dark);
        for (int j = 0; j < 2; j++)
            Flat(root, new Vector3(0.38f, 3.5f, 0.30f), new Vector3(j == 0 ? -1.42f : 1.42f, sy, sw * 0.5f + 0.08f), trim);
        Flat(root, new Vector3(3.3f, 0.42f, 0.32f), new Vector3(0f, sy + 3.5f, sw * 0.5f + 0.08f), trim);
        Flat(root, new Vector3(3.4f, 0.18f, 0.90f), new Vector3(0f, sy - 0.02f, sw * 0.5f + 0.42f), new Color(0.72f, 0.70f, 0.66f));
        Flat(root, new Vector3(1.0f, 2.6f, 0.10f), new Vector3(-0.56f, sy, sw * 0.5f + 0.16f), new Color(0.34f, 0.20f, 0.10f));
        Flat(root, new Vector3(1.0f, 2.6f, 0.10f), new Vector3(0.56f, sy, sw * 0.5f + 0.16f), new Color(0.34f, 0.20f, 0.10f));
        // a lamp stand either side of the door
        for (int l = 0; l < 2; l++)
        {
            float lx = l == 0 ? -2.5f : 2.5f;
            Flat(root, new Vector3(0.14f, 1.5f, 0.14f), new Vector3(lx, sy, sw * 0.5f + 0.6f), new Color(0.30f, 0.30f, 0.32f));
            Flat(root, new Vector3(0.42f, 0.18f, 0.42f), new Vector3(lx, sy + 1.5f, sw * 0.5f + 0.6f), new Color(0.80f, 0.60f, 0.20f));
        }
        // five tiers, each smaller than the one below, which is what makes a gopuram read.
        // Every tier carries pilaster relief on all four faces and a niche in the middle of each face.
        float y = sy + sh;
        float w = 8.4f;
        for (int t = 0; t < 5; t++)
        {
            Box(root, new Vector3(w, 2.3f, w), new Vector3(0f, y, 0f), _cream, stoneWarm);
            Pilasters(root, y, w, 2.3f, 0.92f, 0.30f, 0.20f, trim, true);
            // the lip of each tier, standing proud of the one above it
            Box(root, new Vector3(w + 0.7f, 0.35f, w + 0.7f), new Vector3(0f, y + 2.3f, 0f), _brick, new Color(0.9f, 0.82f, 0.74f));
            y += 2.65f;
            w -= 1.25f;
        }
        // the barrel roof, then the kalasam: pot, neck, three rings and a spire
        Box(root, new Vector3(w + 0.4f, 1.5f, w - 0.4f), new Vector3(0f, y, 0f), _brick, new Color(0.88f, 0.8f, 0.72f));
        float ky = y + 1.5f;
        var gold = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.70f, 0.24f), Metallic = 0.8f, Roughness = 0.3f };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.52f, Height = 0.92f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = gold, Position = new Vector3(0f, ky + 0.42f, 0f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.20f, Height = 0.34f, RadialSegments = 10 },
            MaterialOverride = gold, Position = new Vector3(0f, ky + 1.02f, 0f),
        });
        for (int r = 0; r < 3; r++)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.34f - r * 0.06f, BottomRadius = 0.34f - r * 0.06f, Height = 0.10f, RadialSegments = 10 },
                MaterialOverride = gold, Position = new Vector3(0f, ky + 1.24f + r * 0.24f, 0f),
            });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.26f, Height = 1.30f, RadialSegments = 10 },
            MaterialOverride = gold, Position = new Vector3(0f, ky + 1.95f, 0f),
        });
        // a low wall round the compound, so it sits in a plot rather than on bare ground
        Box(root, new Vector3(14f, 1.0f, 0.5f), new Vector3(0f, 0.14f, -6.8f), _brick, new Color(0.9f, 0.84f, 0.76f));
        Box(root, new Vector3(0.5f, 1.0f, 13.6f), new Vector3(-6.8f, 0.14f, 0f), _brick, new Color(0.9f, 0.84f, 0.76f));
        Box(root, new Vector3(0.5f, 1.0f, 13.6f), new Vector3(6.8f, 0.14f, 0f), _brick, new Color(0.9f, 0.84f, 0.76f));
        GD.Print($"OWSLANDMARK temple at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }

    /// <summary>Vertical ribs standing proud of a square block's four faces, evenly spaced, with a recessed niche in
    /// the middle of each face. This is what stops a gopuram tier reading as a plain stepped box.</summary>
    private static void Pilasters(Node3D root, float y, float w, float h, float step, float ribW, float ribD, Color colour,
        bool niche)
    {
        float half = w * 0.5f;
        int n = Mathf.Max(2, Mathf.FloorToInt((w - 0.6f) / step));
        for (int i = 0; i <= n; i++)
        {
            float p = -half + 0.3f + i * ((w - 0.6f) / n);
            for (int side = 0; side < 4; side++)
            {
                bool alongZ = side < 2;
                float sign = side % 2 == 0 ? 1f : -1f;
                var at = alongZ ? new Vector3(p, y, sign * (half + ribD * 0.5f)) : new Vector3(sign * (half + ribD * 0.5f), y, p);
                var size = alongZ ? new Vector3(ribW, h, ribD) : new Vector3(ribD, h, ribW);
                Flat(root, size, at, colour);
            }
        }
        if (!niche) return;
        for (int side = 0; side < 4; side++)
        {
            bool alongZ = side < 2;
            float sign = side % 2 == 0 ? 1f : -1f;
            var at = alongZ ? new Vector3(0f, y + h * 0.30f, sign * (half + 0.05f)) : new Vector3(sign * (half + 0.05f), y + h * 0.30f, 0f);
            var size = alongZ ? new Vector3(0.86f, h * 0.52f, 0.12f) : new Vector3(0.12f, h * 0.52f, 0.86f);
            Flat(root, size, at, new Color(0.55f, 0.44f, 0.34f));
        }
    }

    /// <summary>A tea shop: one small room, an open front with a counter, a projecting awning and a signboard.</summary>
    public static Node3D TeaShop(Vector3 at, float yaw)
    {
        LoadTextures();
        var root = new Node3D { Name = "TeaShop", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        // the front of the shop is +Z: the road is that way
        var concrete = new Color(0.72f, 0.71f, 0.68f);
        var dark = new Color(0.10f, 0.08f, 0.07f);
        var wood = new Color(0.42f, 0.28f, 0.16f);
        var steel = new Color(0.66f, 0.68f, 0.70f);
        // plinth and floor, so the shop sits on its own ground and not on the grass
        Flat(root, new Vector3(7.2f, 0.14f, 5.8f), new Vector3(0f, -0.14f, 0.4f), concrete);
        Flat(root, new Vector3(6.4f, 0.02f, 5.0f), new Vector3(0f, 0f, 0.2f), new Color(0.34f, 0.32f, 0.30f));
        // three walls and a roof slab: the front is left open so the inside reads from the street
        Box(root, new Vector3(6.4f, 3.0f, 0.28f), new Vector3(0f, 0f, -2.45f), _yellow, new Color(1f, 0.96f, 0.88f));
        Box(root, new Vector3(0.28f, 3.0f, 5.2f), new Vector3(-3.06f, 0f, 0.15f), _yellow, new Color(1f, 0.96f, 0.88f));
        Box(root, new Vector3(0.28f, 3.0f, 5.2f), new Vector3(3.06f, 0f, 0.15f), _yellow, new Color(1f, 0.96f, 0.88f));
        Box(root, new Vector3(7.0f, 0.24f, 5.8f), new Vector3(0f, 3.0f, 0.15f), _cream, new Color(0.95f, 0.93f, 0.90f));
        // a low parapet on the roof, so the top edge is not a bare slab
        Flat(root, new Vector3(7.0f, 0.34f, 0.14f), new Vector3(0f, 3.24f, 2.98f), new Color(0.86f, 0.80f, 0.66f));
        Flat(root, new Vector3(7.0f, 0.34f, 0.14f), new Vector3(0f, 3.24f, -2.68f), new Color(0.86f, 0.80f, 0.66f));
        // the inside back wall, dark, so there is depth behind the counter
        Flat(root, new Vector3(6.2f, 2.9f, 0.1f), new Vector3(0f, 0f, -2.28f), new Color(0.20f, 0.16f, 0.13f));
        // two shelves with packets on them: the goods you see from across the street
        for (int sh = 0; sh < 2; sh++)
        {
            float sy = 0.95f + sh * 0.72f;
            Flat(root, new Vector3(5.6f, 0.06f, 0.44f), new Vector3(0f, sy, -2.02f), wood);
            for (int g = 0; g < 9; g++)
            {
                float gx = -2.4f + g * 0.6f;
                var tint = (g + sh) % 3 == 0 ? new Color(0.82f, 0.24f, 0.20f)
                    : (g + sh) % 3 == 1 ? new Color(0.92f, 0.76f, 0.24f) : new Color(0.26f, 0.48f, 0.62f);
                Flat(root, new Vector3(0.30f, 0.40f, 0.16f), new Vector3(gx, sy + 0.06f, -2.02f), tint);
                Flat(root, new Vector3(0.30f, 0.16f, 0.17f), new Vector3(gx, sy + 0.06f, -2.02f), new Color(0.95f, 0.95f, 0.93f));
            }
        }
        // a rod across the front with packets hanging from it
        Flat(root, new Vector3(6.0f, 0.05f, 0.05f), new Vector3(0f, 2.42f, 1.30f), steel);
        for (int h = 0; h < 7; h++)
        {
            float hx = -2.5f + h * 0.83f;
            var tint = h % 2 == 0 ? new Color(0.90f, 0.44f, 0.12f) : new Color(0.20f, 0.55f, 0.28f);
            Flat(root, new Vector3(0.26f, 0.85f, 0.03f), new Vector3(hx, 1.55f, 1.30f), tint);
        }
        // the counter, its top slab, a glass sweet box and two steel jars
        Flat(root, new Vector3(5.2f, 0.92f, 0.55f), new Vector3(0f, 0f, 1.90f), wood);
        Flat(root, new Vector3(5.3f, 0.07f, 0.66f), new Vector3(0f, 0.92f, 1.90f), new Color(0.30f, 0.30f, 0.32f));
        Flat(root, new Vector3(1.30f, 0.42f, 0.50f), new Vector3(-1.2f, 0.99f, 1.90f), new Color(0.62f, 0.72f, 0.76f));
        var jar = new CylinderMesh { TopRadius = 0.19f, BottomRadius = 0.19f, Height = 0.34f, RadialSegments = 12 };
        for (int j = 0; j < 2; j++)
            root.AddChild(new MeshInstance3D
            {
                Mesh = jar,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = steel, Metallic = 0.6f, Roughness = 0.35f },
                Position = new Vector3(1.1f + j * 0.6f, 1.16f, 1.90f),
            });
        // the awning out over the front, on two posts, with a fascia board
        Flat(root, new Vector3(6.8f, 0.12f, 2.30f), new Vector3(0f, 2.92f, 2.30f), new Color(0.58f, 0.20f, 0.16f));
        Flat(root, new Vector3(6.8f, 0.34f, 0.10f), new Vector3(0f, 2.58f, 3.40f), new Color(0.44f, 0.14f, 0.12f));
        for (int s2 = 0; s2 < 2; s2++)
            Flat(root, new Vector3(0.13f, 2.92f, 0.13f), new Vector3(s2 == 0 ? -3.0f : 3.0f, 0f, 3.36f), new Color(0.32f, 0.32f, 0.34f));
        // the signboard above the awning, facing the road
        Flat(root, new Vector3(5.6f, 0.90f, 0.10f), new Vector3(0f, 3.05f, 3.34f), new Color(0.96f, 0.90f, 0.42f));
        Flat(root, new Vector3(5.6f, 0.10f, 0.11f), new Vector3(0f, 3.05f, 3.35f), new Color(0.70f, 0.12f, 0.10f));
        var sign = new Label3D
        {
            Text = "TEA KADAI",
            FontSize = 96,
            PixelSize = 0.0042f,
            Modulate = new Color(0.16f, 0.10f, 0.06f),
            Position = new Vector3(0f, 3.50f, 3.41f),
            NoDepthTest = false,
            OutlineSize = 0,
        };
        root.AddChild(sign);
        // a step up to the counter, a bench outside and a stool
        Flat(root, new Vector3(2.4f, 0.14f, 0.60f), new Vector3(0f, -0.14f, 2.60f), concrete);
        Flat(root, new Vector3(2.4f, 0.10f, 0.48f), new Vector3(-1.6f, 0.42f, 3.90f), wood);
        for (int l = 0; l < 2; l++)
            Flat(root, new Vector3(0.10f, 0.42f, 0.42f), new Vector3(-2.6f + l * 2.0f, 0f, 3.90f), new Color(0.30f, 0.30f, 0.32f));
        Flat(root, new Vector3(0.38f, 0.44f, 0.38f), new Vector3(1.7f, 0f, 3.90f), new Color(0.72f, 0.22f, 0.18f));
        // a vent pipe on the roof, so the roofline is not flat
        Flat(root, new Vector3(0.22f, 1.10f, 0.22f), new Vector3(2.4f, 3.24f, -1.6f), new Color(0.50f, 0.50f, 0.52f));
        GD.Print($"OWSLANDMARK teashop at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }

    /// <summary>A petrol bunk: a canopy on four columns, a kiosk under it and two pumps.</summary>
    public static Node3D PetrolBunk(Vector3 at, float yaw)
    {
        LoadTextures();
        var root = new Node3D { Name = "PetrolBunk", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        var concrete = new Color(0.62f, 0.62f, 0.60f);
        var brick = new Color(0.90f, 0.84f, 0.76f);
        // the forecourt: a paved apron under the whole compound, so the bunk is not a canopy floating on grass
        Flat(root, new Vector3(26.4f, 1.4f, 26.4f), new Vector3(0f, -1.18f, 0f), concrete);
        Flat(root, new Vector3(18f, 0.22f, 12f), new Vector3(0f, 0f, 0f), new Color(0.70f, 0.70f, 0.69f));
        // the compound wall, with a drive-through gap on the front and the back so a vehicle can come in and leave
        Box(root, new Vector3(0.35f, 1.1f, 26f), new Vector3(-13f, 0f, 0f), _brick, brick);
        Box(root, new Vector3(0.35f, 1.1f, 26f), new Vector3(13f, 0f, 0f), _brick, brick);
        foreach (float zs in new[] { -13f, 13f })
        {
            Box(root, new Vector3(8.4f, 1.1f, 0.35f), new Vector3(-8.8f, 0f, zs), _brick, brick);
            Box(root, new Vector3(8.4f, 1.1f, 0.35f), new Vector3(8.8f, 0f, zs), _brick, brick);
            Flat(root, new Vector3(0.75f, 1.75f, 0.75f), new Vector3(-4.6f, 0f, zs), new Color(0.86f, 0.84f, 0.80f));
            Flat(root, new Vector3(0.75f, 1.75f, 0.75f), new Vector3(4.6f, 0f, zs), new Color(0.86f, 0.84f, 0.80f));
        }
        // the canopy on four columns, with a fascia board and a sign across the front edge
        foreach (float sx in new[] { -7.5f, 7.5f })
            foreach (float sz in new[] { -4.5f, 4.5f })
                Flat(root, new Vector3(0.45f, 5.2f, 0.45f), new Vector3(sx, 0.22f, sz), new Color(0.78f, 0.78f, 0.80f));
        Flat(root, new Vector3(19f, 0.9f, 13f), new Vector3(0f, 5.42f, 0f), new Color(0.90f, 0.90f, 0.92f));
        Flat(root, new Vector3(19f, 0.28f, 13f), new Vector3(0f, 6.32f, 0f), new Color(0.16f, 0.35f, 0.55f));
        Flat(root, new Vector3(12f, 1.0f, 0.14f), new Vector3(0f, 6.60f, 6.52f), new Color(0.96f, 0.94f, 0.88f));
        Flat(root, new Vector3(12f, 0.16f, 0.15f), new Vector3(0f, 6.60f, 6.53f), new Color(0.72f, 0.14f, 0.12f));
        // the office, with a door and a window
        Box(root, new Vector3(4.2f, 3.0f, 3.2f), new Vector3(-6.0f, 0.22f, -3.2f), _cream, new Color(1f, 0.97f, 0.92f));
        Flat(root, new Vector3(1.6f, 0.9f, 0.1f), new Vector3(-6.0f, 1.9f, -1.55f), new Color(0.12f, 0.14f, 0.16f));
        Flat(root, new Vector3(1.0f, 2.1f, 0.1f), new Vector3(-4.6f, 0.22f, -1.55f), new Color(0.30f, 0.20f, 0.12f));
        // two pumps on their island
        foreach (float sx in new[] { 1.5f, 5.0f })
        {
            Flat(root, new Vector3(0.9f, 1.7f, 0.6f), new Vector3(sx, 0.22f, 0.5f), new Color(0.88f, 0.86f, 0.82f));
            Flat(root, new Vector3(0.95f, 0.5f, 0.65f), new Vector3(sx, 1.92f, 0.5f), new Color(0.72f, 0.14f, 0.12f));
        }
        // the price totem by the gate, and a couple of tyre stacks against the wall
        Flat(root, new Vector3(0.5f, 3.2f, 0.5f), new Vector3(6.6f, 0f, 10.4f), new Color(0.55f, 0.55f, 0.57f));
        Flat(root, new Vector3(2.8f, 1.6f, 0.28f), new Vector3(6.6f, 3.2f, 10.4f), new Color(0.96f, 0.86f, 0.24f));
        Flat(root, new Vector3(2.8f, 0.34f, 0.30f), new Vector3(6.6f, 3.2f, 10.41f), new Color(0.20f, 0.20f, 0.22f));
        var tyre = new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.44f, Height = 0.30f, RadialSegments = 12 };
        for (int t = 0; t < 2; t++)
            for (int k = 0; k < 3; k++)
                root.AddChild(new MeshInstance3D
                {
                    Mesh = tyre,
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.95f },
                    Position = new Vector3(11.0f + t * 1.1f, 0.15f + k * 0.31f, -7.5f),
                });
        GD.Print($"OWSLANDMARK bunk at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }
}
