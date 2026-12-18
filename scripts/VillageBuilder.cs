using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

/// <summary>A Tamil village, built in the map's own Village area: small houses at one or two storeys with tiled or
/// thatched roofs round a dirt lane, a well and a water tank, a shrine at the head of the lane, cattle and a cart, and
/// field edges beyond the last house. Nothing here is taller than two storeys and there is no kerb or shopfront glass,
/// so it cannot read as the city grid.</summary>
public static class VillageBuilder
{
    private static Texture2D _mud, _plaster, _mudWall, _limeWall, _thatch, _tile;
    private static float _groundY;
    private static float _sandLift;
    private static float _shoreZ = -1f;
    /// <summary>Distance down the lane from the village centre to the water, for the fishing variant (0 when none).</summary>
    public static float LastShoreZ => _shoreZ > 0f ? _shoreZ : 0f;
    private static Vector3 _rootPos;
    private static float _rootYaw;

    private static void LoadTextures()
    {
        _mud ??= GD.Load<Texture2D>("res://assets/pack/building_pack_brick.jpg");
        _plaster ??= GD.Load<Texture2D>("res://assets/pack/building_pack_cream.jpg");
        // the village gets its own wall and roof surfaces, made here rather than borrowed from the city pack, so a
        // village house does not read as a city building with a different colour
        _mudWall ??= Noise(new Color(0.62f, 0.50f, 0.38f), 0.05f, false, 0.35f);
        _limeWall ??= Noise(new Color(0.86f, 0.82f, 0.74f), 0.035f, false, 0.30f);
        _thatch ??= Noise(new Color(0.70f, 0.58f, 0.32f), 0.07f, true, 0.55f);
        _tile ??= Courses(new Color(0.60f, 0.26f, 0.19f), 0.05f);
    }

    /// <summary>Terracotta country tile: rows of tile courses with a darker joint line every few pixels.</summary>
    private static ImageTexture Courses(Color baseCol, float variance)
    {
        const int n = 96;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgb8);
        var rng = new System.Random(3319);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float v = (float)(rng.NextDouble() - 0.5) * 2f * variance;
                if (y % 8 == 0) v -= 0.09f;                    // the joint between courses
                if ((x + (y / 8) * 4) % 9 == 0) v -= 0.05f;    // the joint between tiles in a course
                img.SetPixel(x, y, new Color(
                    Mathf.Clamp(baseCol.R + v, 0f, 1f),
                    Mathf.Clamp(baseCol.G + v, 0f, 1f),
                    Mathf.Clamp(baseCol.B + v, 0f, 1f)));
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>A small generated texture: base colour with grain, and optional vertical streaks for thatch.</summary>
    private static ImageTexture Noise(Color baseCol, float variance, bool streaks, float streakStrength)
    {
        const int n = 96;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgb8);
        var rng = new System.Random(7717);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float v = (float)(rng.NextDouble() - 0.5) * 2f * variance;
                if (streaks)
                {
                    float column = Mathf.Sin(x * 2.1f) * 0.5f + Mathf.Sin(x * 0.7f + 1.3f) * 0.5f;
                    v += column * streakStrength * 0.12f;
                    v += ((y % 7) == 0 ? -0.02f : 0f);
                }
                img.SetPixel(x, y, new Color(
                    Mathf.Clamp(baseCol.R + v, 0f, 1f),
                    Mathf.Clamp(baseCol.G + v * 0.95f, 0f, 1f),
                    Mathf.Clamp(baseCol.B + v * 0.9f, 0f, 1f)));
            }
        }
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static MeshInstance3D Wall(Node3D parent, Vector3 size, Vector3 at, Texture2D tex, Color tint)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = tex,
            AlbedoColor = tint,
            Roughness = 0.95f,
            Uv1Scale = new Vector3(Mathf.Max(1f, size.X / 5f), Mathf.Max(1f, size.Y / 5f), 1f),
        };
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = at + new Vector3(0f, size.Y * 0.5f, 0f),
        };
        parent.AddChild(mi);
        return mi;
    }

    private static MeshInstance3D Solid(Node3D parent, Vector3 size, Vector3 at, Color colour)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = colour,
                Roughness = 0.9f,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            },
            Position = at + new Vector3(0f, size.Y * 0.5f, 0f),
        };
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>A patch of ground that follows the terrain, drawn with both windings so it cannot be culled.</summary>
    private static void Ground(Node3D parent, Vector3 centre, float halfX, float halfZ, float lift, Color colour)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int nx = 2, nz = 4;
        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < nz; j++)
            {
                float x0 = centre.X - halfX + 2f * halfX * i / nx, x1 = centre.X - halfX + 2f * halfX * (i + 1) / nx;
                float z0 = centre.Z - halfZ + 2f * halfZ * j / nz, z1 = centre.Z - halfZ + 2f * halfZ * (j + 1) / nz;
                // Ground() is given world coordinates, so every vertex is taken back into the village's local space.
                // The quad sits at the highest of its four corners: the terrain mesh is coarse (2 m a pixel) and on a
                // slope its interpolated surface rises above the sampled height, which buried the lane and made it
                // show as slivers.
                float hq = Mathf.Max(Mathf.Max(MapImport.HeightAt(x0, z0), MapImport.HeightAt(x0, z1)),
                    Mathf.Max(MapImport.HeightAt(x1, z0), MapImport.HeightAt(x1, z1))) + lift - _groundY;
                // and turned back through the village's own yaw, or a village whose lane runs east-west gets its lane
                // rotated off the houses
                float cs = Mathf.Cos(_rootYaw), sn = Mathf.Sin(_rootYaw);
                Vector3 L(float wx, float wz)
                {
                    float dx = wx - _rootPos.X, dz = wz - _rootPos.Z;
                    return new Vector3(dx * cs - dz * sn, hq, dx * sn + dz * cs);
                }
                var a = L(x0, z0);
                var b = L(x0, z1);
                var c = L(x1, z1);
                var d = L(x1, z0);
                // Godot front faces are clockwise: a horizontal quad only faces up when (b-a)x(c-b).Y is negative,
                // so the order is chosen by that test instead of drawing both and letting them fight
                bool flip = (b - a).Cross(c - b).Y > 0f;
                var tris = flip ? new[] { (a, c, b), (a, d, c) } : new[] { (a, b, c), (a, c, d) };
                foreach (var (p, q, r) in tris)
                {
                    st.SetNormal(Vector3.Up);
                    st.AddVertex(p);
                    st.AddVertex(q);
                    st.AddVertex(r);
                }
            }
        }
        var mesh = st.Commit();
        parent.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // unshaded: the terrain's shadow map bands a thin patch laid just above it, and a packed-earth lane has
            // no specular to lose by being flat lit
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = colour,
                Roughness = 1f,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            },
        });
    }

    /// <summary>A packed-earth surface built from buried boxes, laid along the village's own local axis. Boxes are
    /// used rather than a generated quad mesh: every other piece of village geometry is a box and renders correctly
    /// under the village's yaw, while the quad strip drew black at a turned village.</summary>
    private static void Strip(Node3D root, float lx, float lz, float width, float length, Color colour, bool alongX = false, float lift = 0f)
    {
        float cs = Mathf.Cos(_rootYaw), sn = Mathf.Sin(_rootYaw);
        float segLen = 5f;
        int n = Mathf.Max(1, Mathf.CeilToInt(length / segLen));
        float step = length / n;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = colour,
            Roughness = 1f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        for (int i = 0; i < n; i++)
        {
            float off = -length * 0.5f + step * (i + 0.5f);
            float cx = alongX ? lx + off : lx;
            float cz = alongX ? lz : lz + off;
            float wx = _rootPos.X + cx * cs + cz * sn;
            float wz = _rootPos.Z - cx * sn + cz * cs;
            float top = MapImport.HeightAt(wx, wz) + 0.35f + lift - _groundY;
            float boxH = 1.2f + lift * 2f;
            var size = alongX ? new Vector3(step + 0.1f, boxH, width) : new Vector3(width, boxH, step + 0.1f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = mat,
                Position = new Vector3(cx, top - boxH * 0.5f, cz),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    /// <summary>A packed-earth apron under the whole village, laid as a grid of buried boxes. The map's own ground
    /// under some village plots is a dark piece; this covers it so the village stands on its own earth.</summary>
    private static void Apron(Node3D root, float halfX, float halfZ, Color colour, float lift = 0f)
    {
        float cs = Mathf.Cos(_rootYaw), sn = Mathf.Sin(_rootYaw);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = colour,
            Roughness = 1f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        const float cell = 8f;
        int nx = Mathf.Max(1, Mathf.CeilToInt(halfX * 2f / cell));
        int nz = Mathf.Max(1, Mathf.CeilToInt(halfZ * 2f / cell));
        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < nz; j++)
            {
                float cx = -halfX + (i + 0.5f) * (halfX * 2f / nx);
                float cz = -halfZ + (j + 0.5f) * (halfZ * 2f / nz);
                float wx = _rootPos.X + cx * cs + cz * sn;
                float wz = _rootPos.Z - cx * sn + cz * cs;
                float top = MapImport.HeightAt(wx, wz) + 0.30f + lift - _groundY;
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(halfX * 2f / nx + 0.1f, 1.4f + lift * 2f, halfZ * 2f / nz + 0.1f) },
                    MaterialOverride = mat,
                    Position = new Vector3(cx, top - (1.4f + lift * 2f) * 0.5f, cz),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
    }

    /// <summary>One village house: a plinth, mud or plastered walls, a door and a window, a veranda, and either a tiled
    /// gable roof or a thatched slope. One or two storeys, never more.</summary>
    private static void House(Node3D parent, Vector3 at, float yaw, float w, float d, int floors, bool thatch, Color tint)
    {
        var root = new Node3D { Name = "House", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        float wallH = floors == 1 ? 2.9f : 5.4f;
        Solid(root, new Vector3(w + 0.8f, 0.35f, d + 0.8f), new Vector3(0f, -0.35f, 0f), new Color(0.60f, 0.55f, 0.46f));
        Wall(root, new Vector3(w, wallH, d), new Vector3(0f, 0f, 0f), floors == 1 ? _limeWall : _mudWall, tint);
        // the door and one window on the lane face (+Z)
        Solid(root, new Vector3(1.0f, 2.1f, 0.12f), new Vector3(-w * 0.18f, 0f, d * 0.5f), new Color(0.30f, 0.18f, 0.10f));
        Solid(root, new Vector3(0.9f, 0.8f, 0.12f), new Vector3(w * 0.24f, 1.15f, d * 0.5f), new Color(0.10f, 0.10f, 0.11f));
        // a veranda slab under the eave
        Solid(root, new Vector3(w * 0.75f, 0.16f, 1.5f), new Vector3(0f, 0f, d * 0.5f + 0.75f), new Color(0.66f, 0.62f, 0.55f));
        for (int i = 0; i < 2; i++)
            Solid(root, new Vector3(0.16f, 2.2f, 0.16f), new Vector3(i == 0 ? -w * 0.34f : w * 0.34f, 0f, d * 0.5f + 1.35f),
                new Color(0.42f, 0.30f, 0.18f));
        if (floors == 2)
        {
            Solid(root, new Vector3(w * 0.9f, 0.14f, 0.9f), new Vector3(0f, 2.7f, d * 0.5f + 0.45f), new Color(0.62f, 0.58f, 0.52f));
            for (int i = 0; i < 4; i++)
                Solid(root, new Vector3(0.08f, 0.7f, 0.08f), new Vector3(-w * 0.4f + i * w * 0.27f, 2.84f, d * 0.5f + 0.85f),
                    new Color(0.35f, 0.33f, 0.30f));
        }
        // roof: a thatched slope or a tiled gable with a ridge
        if (thatch)
        {
            var roof = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(w + 1.4f, 0.34f, d + 1.6f) },
                MaterialOverride = new StandardMaterial3D { AlbedoTexture = _thatch, AlbedoColor = new Color(1f, 0.98f, 0.94f), Roughness = 1f },
                Position = new Vector3(0f, wallH + 0.34f, 0f),
                Rotation = new Vector3(0.10f, 0f, 0f),
            };
            root.AddChild(roof);
        }
        else
        {
            for (int s = 0; s < 2; s++)
            {
                var slab = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(w + 1.0f, 0.22f, d * 0.58f + 0.9f) },
                    MaterialOverride = new StandardMaterial3D
                    {
                        AlbedoTexture = _tile, AlbedoColor = new Color(1f, 1f, 1f), Roughness = 0.9f,
                        Uv1Scale = new Vector3(3f, 2f, 1f),
                    },
                    Position = new Vector3(0f, wallH + 0.36f, s == 0 ? d * 0.24f : -d * 0.24f),
                    Rotation = new Vector3(s == 0 ? -0.22f : 0.22f, 0f, 0f),
                };
                root.AddChild(slab);
            }
            Solid(root, new Vector3(w + 1.1f, 0.18f, 0.32f), new Vector3(0f, wallH + 0.74f, 0f), new Color(0.48f, 0.21f, 0.16f));
        }
    }

    /// <summary>A village well: a stone kerb round the shaft, two posts and a small tiled hood.</summary>
    private static void Well(Node3D parent, Vector3 at)
    {
        var root = new Node3D { Name = "Well", Position = at };
        parent.AddChild(root);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.35f, BottomRadius = 1.45f, Height = 0.95f, RadialSegments = 14 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.60f, 0.55f), Roughness = 0.95f },
            Position = new Vector3(0f, 0.42f, 0f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.95f, BottomRadius = 0.95f, Height = 0.10f, RadialSegments = 14 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.06f, 0.09f, 0.10f), Roughness = 0.6f },
            Position = new Vector3(0f, 0.90f, 0f),
        });
        for (int i = 0; i < 2; i++)
            Solid(root, new Vector3(0.16f, 2.3f, 0.16f), new Vector3(i == 0 ? -1.0f : 1.0f, 0f, 0f), new Color(0.42f, 0.30f, 0.18f));
        var hood = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.8f, 0.18f, 2.0f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.66f, 0.30f, 0.22f), Roughness = 0.9f },
            Position = new Vector3(0f, 2.4f, 0f),
            Rotation = new Vector3(0.12f, 0f, 0f),
        };
        root.AddChild(hood);
    }

    /// <summary>The shrine at the head of the lane: a platform, a small sanctum, a tiered tower and a kalasam.</summary>
    private static void Shrine(Node3D parent, Vector3 at, float yaw)
    {
        var root = new Node3D { Name = "Shrine", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        var stone = new Color(0.94f, 0.90f, 0.82f);
        Solid(root, new Vector3(6.0f, 0.45f, 5.0f), new Vector3(0f, -0.45f, 0f), new Color(0.70f, 0.67f, 0.60f));
        Wall(root, new Vector3(2.4f, 2.4f, 2.4f), new Vector3(0f, 0f, 0f), _plaster, stone);
        Solid(root, new Vector3(0.9f, 1.7f, 0.12f), new Vector3(0f, 0f, 1.22f), new Color(0.08f, 0.07f, 0.06f));
        // three tiers over the sanctum
        float y = 2.4f, w = 2.7f;
        for (int t = 0; t < 3; t++)
        {
            Solid(root, new Vector3(w, 0.95f, w), new Vector3(0f, y, 0f), stone);
            Solid(root, new Vector3(w + 0.3f, 0.16f, w + 0.3f), new Vector3(0f, y + 0.95f, 0f), new Color(0.84f, 0.76f, 0.64f));
            y += 1.11f;
            w -= 0.42f;
        }
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.26f, Height = 0.9f, RadialSegments = 10 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.88f, 0.70f, 0.24f), Metallic = 0.8f, Roughness = 0.3f },
            Position = new Vector3(0f, y + 0.45f, 0f),
        });
        // a lamp pillar and a flag post in front
        Solid(root, new Vector3(0.5f, 1.5f, 0.5f), new Vector3(-1.9f, 0f, 2.1f), new Color(0.80f, 0.76f, 0.68f));
        Solid(root, new Vector3(0.14f, 4.2f, 0.14f), new Vector3(1.9f, 0f, 2.1f), new Color(0.50f, 0.36f, 0.20f));
        Solid(root, new Vector3(0.9f, 0.6f, 0.06f), new Vector3(2.35f, 3.5f, 2.1f), new Color(0.80f, 0.24f, 0.16f));
    }

    /// <summary>A cow: a barrel body, a neck carrying the head, a muzzle, ears, horns, a hump on the bull, four legs
    /// with a knee joint, and a tail with a tuft. Small, but it reads as an animal rather than a box on stilts.</summary>
    private static void Cow(Node3D parent, Vector3 at, float yaw, Color hide, bool bull = false)
    {
        var root = new Node3D { Name = "Cow", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        var mat = new StandardMaterial3D { AlbedoColor = hide, Roughness = 0.95f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.24f, 0.20f), Roughness = 0.9f };
        var horn = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.78f, 0.66f), Roughness = 0.7f };
        // barrel of the body, slightly narrower at the back
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.62f, 0.68f, 1.30f) },
            MaterialOverride = mat, Position = new Vector3(0f, 0.98f, -0.05f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.52f, 0.56f, 0.34f) },
            MaterialOverride = mat, Position = new Vector3(0f, 0.94f, -0.72f),
        });
        // the hump, on a bull
        if (bull)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.24f, Height = 0.40f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = mat, Position = new Vector3(0f, 1.34f, 0.28f),
            });
        // neck, head, muzzle
        var neck = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.46f, 0.52f) },
            MaterialOverride = mat, Position = new Vector3(0f, 1.14f, 0.66f), Rotation = new Vector3(0.42f, 0f, 0f),
        };
        root.AddChild(neck);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.32f, 0.46f) },
            MaterialOverride = mat, Position = new Vector3(0f, 1.20f, 0.98f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.20f, 0.22f) },
            MaterialOverride = dark, Position = new Vector3(0f, 1.10f, 1.22f),
        });
        // ears and horns
        for (int i = 0; i < 2; i++)
        {
            float sgn = i == 0 ? -1f : 1f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.20f, 0.07f, 0.12f) },
                MaterialOverride = mat, Position = new Vector3(sgn * 0.22f, 1.34f, 0.94f), Rotation = new Vector3(0f, 0f, sgn * 0.35f),
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.045f, Height = 0.26f, RadialSegments = 6 },
                MaterialOverride = horn, Position = new Vector3(sgn * 0.15f, 1.44f, 1.02f), Rotation = new Vector3(0f, 0f, sgn * 0.55f),
            });
        }
        // four legs, each with an upper and a lower part, so there is a knee
        for (int i = 0; i < 4; i++)
        {
            float lx = i % 2 == 0 ? -0.22f : 0.22f;
            float lz = i < 2 ? 0.46f : -0.52f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.17f, 0.44f, 0.20f) },
                MaterialOverride = mat, Position = new Vector3(lx, 0.62f, lz),
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.42f, 0.14f) },
                MaterialOverride = mat, Position = new Vector3(lx, 0.21f, lz + 0.03f),
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.14f, 0.09f, 0.17f) },
                MaterialOverride = dark, Position = new Vector3(lx, 0.045f, lz + 0.03f),
            });
        }
        // tail with a tuft
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.60f, 0.06f) },
            MaterialOverride = mat, Position = new Vector3(0f, 0.72f, -0.92f), Rotation = new Vector3(0.12f, 0f, 0f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.10f, 0.18f, 0.10f) },
            MaterialOverride = dark, Position = new Vector3(0f, 0.36f, -0.98f),
        });
    }

    /// <summary>A bullock cart: two spoked wheels, a plank bed with side rails, and two shafts with a yoke bar.</summary>
    private static void Cart(Node3D parent, Vector3 at, float yaw)
    {
        var root = new Node3D { Name = "Cart", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.32f, 0.18f), Roughness = 0.9f };
        var darkWood = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.23f, 0.13f), Roughness = 0.95f };
        for (int i = 0; i < 2; i++)
        {
            float wx = i == 0 ? -0.92f : 0.92f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.76f, BottomRadius = 0.76f, Height = 0.12f, RadialSegments = 16 },
                MaterialOverride = darkWood, Position = new Vector3(wx, 0.78f, -0.15f), Rotation = new Vector3(0f, 0f, Mathf.Pi * 0.5f),
            });
            for (int sp = 0; sp < 6; sp++)
            {
                float a2 = sp * Mathf.Pi / 6f;
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.06f, 1.42f, 0.07f) },
                    MaterialOverride = wood,
                    Position = new Vector3(wx, 0.78f, -0.15f),
                    Rotation = new Vector3(a2, 0f, 0f),
                });
            }
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.16f, 0.16f) },
                MaterialOverride = darkWood, Position = new Vector3(wx, 0.78f, -0.15f),
            });
        }
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.9f, 0.12f, 2.7f) }, MaterialOverride = wood, Position = new Vector3(0f, 1.36f, 0f) });
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -0.92f : 0.92f;
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.40f, 2.6f) }, MaterialOverride = wood, Position = new Vector3(sx, 1.62f, 0f) });
        }
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.9f, 0.40f, 0.08f) }, MaterialOverride = wood, Position = new Vector3(0f, 1.62f, -1.3f) });
        // the shafts, and the yoke bar across the front
        for (int i = 0; i < 2; i++)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.10f, 0.10f, 2.3f) },
                MaterialOverride = darkWood, Position = new Vector3(i == 0 ? -0.45f : 0.45f, 1.28f, 2.35f),
            });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.2f, 0.12f, 0.14f) }, MaterialOverride = darkWood, Position = new Vector3(0f, 1.30f, 3.40f) });
    }

    /// <summary>A village water tank on a stand, the one every Tamil village has.</summary>
    private static void WaterTank(Node3D parent, Vector3 at)
    {
        var root = new Node3D { Name = "WaterTank", Position = at };
        parent.AddChild(root);
        var steel = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.32f, 0.34f), Roughness = 0.7f, Metallic = 0.3f };
        for (int i = 0; i < 4; i++)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.18f, 3.0f, 0.18f) },
                MaterialOverride = steel,
                Position = new Vector3(i % 2 == 0 ? -1.1f : 1.1f, 1.5f, i < 2 ? -1.1f : 1.1f),
            });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.7f, BottomRadius = 1.7f, Height = 2.0f, RadialSegments = 14 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.34f, 0.30f), Roughness = 0.8f },
            Position = new Vector3(0f, 4.0f, 0f),
        });
    }

    /// <summary>Field edges: low earth bunds with a few crop rows inside them, out past the last house.</summary>
    private static void Fields(Node3D parent, Vector3 centre, int count, System.Random rng)
    {
        var root = new Node3D { Name = "Fields", Position = centre };
        parent.AddChild(root);
        var earth = new Color(0.46f, 0.38f, 0.26f);
        var crop = new Color(0.30f, 0.46f, 0.20f);
        for (int f = 0; f < count; f++)
        {
            float fx = (float)(rng.NextDouble() - 0.5) * 70f;
            float fz = 26f + f * 17f + (float)(rng.NextDouble() - 0.5) * 8f;
            float w = 14f + (float)rng.NextDouble() * 10f, d = 11f + (float)rng.NextDouble() * 6f;
            float gy = MapImport.HeightAt(centre.X + fx, centre.Z + fz) - _groundY;
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float sgn = side % 2 == 0 ? 1f : -1f;
                var size = alongX ? new Vector3(w, 0.30f, 0.5f) : new Vector3(0.5f, 0.30f, d);
                var off = alongX ? new Vector3(0f, 0f, sgn * d * 0.5f) : new Vector3(sgn * w * 0.5f, 0f, 0f);
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = size },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = earth, Roughness = 1f },
                    Position = new Vector3(fx + off.X - _rootPos.X + centre.X, gy + 0.15f, fz + off.Z - _rootPos.Z + centre.Z),
                });
            }
            for (int r = 0; r < 5; r++)
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(w * 0.82f, 0.16f, 0.5f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = crop, Roughness = 1f },
                    Position = new Vector3(fx - _rootPos.X + centre.X, gy + 0.10f, fz - d * 0.35f + r * d * 0.18f - _rootPos.Z + centre.Z),
                });
        }
    }

    /// <summary>The fish shed at the head of the lane: an open-fronted shed with a tin roof, an auction slab and crates.</summary>
    private static void FishShed(Node3D parent, Vector3 at, float yaw)
    {
        var root = new Node3D { Name = "FishShed", Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        parent.AddChild(root);
        var wood = new Color(0.42f, 0.31f, 0.20f);
        for (int i = 0; i < 4; i++)
        {
            float px = i < 2 ? -3.0f : 3.0f, pz = i % 2 == 0 ? -2.6f : 2.6f;
            Solid(root, new Vector3(0.22f, 3.0f, 0.22f), new Vector3(px, 0f, pz), wood);
        }
        // back and side walls, the front left open to the lane
        Solid(root, new Vector3(6.4f, 2.9f, 0.18f), new Vector3(0f, 0f, -2.6f), new Color(0.52f, 0.42f, 0.30f));
        Solid(root, new Vector3(0.18f, 2.9f, 5.4f), new Vector3(-3.0f, 0f, 0f), new Color(0.52f, 0.42f, 0.30f));
        Solid(root, new Vector3(0.18f, 2.9f, 5.4f), new Vector3(3.0f, 0f, 0f), new Color(0.52f, 0.42f, 0.30f));
        // corrugated tin roof, overhanging the open front
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(7.0f, 0.10f, 6.6f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.47f, 0.45f), Metallic = 0.35f, Roughness = 0.6f },
            Position = new Vector3(0f, 3.15f, 0.2f),
            Rotation = new Vector3(0.06f, 0f, 0f),
        });
        // the auction slab, and crates of the morning's catch
        Solid(root, new Vector3(4.6f, 0.16f, 1.5f), new Vector3(0f, 0.85f, -1.0f), new Color(0.66f, 0.62f, 0.54f));
        for (int i = 0; i < 4; i++)
            Solid(root, new Vector3(0.18f, 0.85f, 0.18f), new Vector3(-2.0f + i * 1.35f, 0f, -1.0f), wood);
        for (int i = 0; i < 3; i++)
            Solid(root, new Vector3(0.9f, 0.6f, 0.9f), new Vector3(-2.2f + i * 1.2f, 0f, 1.4f), new Color(0.58f, 0.46f, 0.30f));
    }

    /// <summary>Boats pulled up on the shore, nets drying on frames and a jetty out over the water, for the fishing
    /// village. Everything is placed by reading the map's own waterline: the boats sit on the beach, and the jetty's
    /// posts reach down to the bed so nothing floats.</summary>
    private static void Boats(Node3D parent, Vector3 at, System.Random rng)
    {
        float cs = Mathf.Cos(_rootYaw), sn = Mathf.Sin(_rootYaw);
        float Lx(float lz) => at.X + lz * sn;
        float Lz(float lz) => at.Z + lz * cs;
        // walk the lane's own direction until the ground comes down to the water
        float shoreZ = _shoreZ;
        if (shoreZ < 0f)
            for (float z = 8f; z <= 240f; z += 2f)
                if (MapImport.HeightAt(Lx(z), Lz(z)) < MapImport.WaterY + 0.05f) { shoreZ = z; break; }
        GD.Print($"OWSLANDMARK shore label={parent.Name} localZ={shoreZ:F0} waterY={MapImport.WaterY:F2}");
        if (shoreZ < 0f) return;

        var hull = new Color(0.36f, 0.27f, 0.19f);
        var paint = new Color(0.26f, 0.44f, 0.54f);
        for (int b = 0; b < 4; b++)
        {
            float bx = -8f + b * 4.2f + (float)rng.NextDouble() * 1.5f;
            float bz = shoreZ - 2f - (float)rng.NextDouble() * 4f;
            float wx = at.X + bx * cs + bz * sn, wz = at.Z - bx * sn + bz * cs;
            float gy = MapImport.HeightAt(wx, wz) - at.Y + _sandLift;
            var boat = new Node3D { Name = "Boat", Position = new Vector3(bx, gy, bz), Rotation = new Vector3(0f, (float)rng.NextDouble() * 0.6f - 0.3f, 0f) };
            parent.AddChild(boat);
            // a hull, not a crate: a floor, two flared sides whose tops rise toward the bow, a transom and a raked prow
            var woodMat = new StandardMaterial3D { AlbedoColor = hull, Roughness = 0.95f };
            var paintMat = new StandardMaterial3D { AlbedoColor = paint, Roughness = 0.9f };
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.15f, 0.16f, 3.4f) },
                MaterialOverride = woodMat,
                Position = new Vector3(0f, 0.14f, 0f),
            });
            for (int sd = 0; sd < 2; sd++)
            {
                float sx = sd == 0 ? -1f : 1f;
                // the side plank flares out and its top line rises toward the bow, which is the sheer
                boat.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.10f, 0.62f, 3.3f) },
                    MaterialOverride = woodMat,
                    Position = new Vector3(sx * 0.62f, 0.44f, -0.1f),
                    Rotation = new Vector3(0f, 0f, sx * 0.13f),
                });
                boat.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.13f, 3.3f) },
                    MaterialOverride = paintMat,
                    Position = new Vector3(sx * 0.66f, 0.76f, -0.1f),
                    Rotation = new Vector3(0f, 0f, sx * 0.13f),
                });
            }
            // transom at the stern, and a prow that rakes forward and up
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.3f, 0.55f, 0.10f) },
                MaterialOverride = woodMat,
                Position = new Vector3(0f, 0.40f, -1.72f),
            });
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.66f, 0.12f) },
                MaterialOverride = woodMat,
                Position = new Vector3(0f, 0.52f, 1.82f),
                Rotation = new Vector3(-0.35f, 0f, 0f),
            });
            // a thwart across the middle and an oar lying in the boat
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.10f, 0.30f) },
                MaterialOverride = woodMat,
                Position = new Vector3(0f, 0.62f, 0.1f),
            });
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 2.4f) },
                MaterialOverride = woodMat,
                Position = new Vector3(0.35f, 0.72f, 0.3f),
                Rotation = new Vector3(0f, 0.10f, 0f),
            });
        }
        // nets drying on frames, set back from the water so they read against the boats
        for (int n = 0; n < 3; n++)
        {
            float nx = -9f + n * 9f, nz = shoreZ - 14f - n * 3f;
            float wx = at.X + nx * cs + nz * sn, wz = at.Z - nx * sn + nz * cs;
            float gy = MapImport.HeightAt(wx, wz) - at.Y + _sandLift;
            for (int i = 0; i < 2; i++)
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.12f, 2.2f, 0.12f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.32f, 0.20f), Roughness = 1f },
                    Position = new Vector3(nx + (i == 0 ? -1.6f : 1.6f), gy + 1.1f, nz),
                });
            parent.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(3.4f, 1.4f, 0.06f) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.32f, 0.27f), Roughness = 1f },
                Position = new Vector3(nx, gy + 1.4f, nz),
                Rotation = new Vector3(0.18f, 0f, 0f),
            });
        }
        // the jetty: a plank deck on posts that reach the bed, running out from the waterline
        float deckY = MapImport.WaterY + 0.55f - at.Y + _sandLift * 0.5f;
        const float jLen = 16f, jWide = 2.6f;
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(jWide, 0.14f, jLen) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.48f, 0.38f, 0.26f), Roughness = 1f },
            Position = new Vector3(9.5f, deckY, shoreZ - 1f + jLen * 0.5f),
        });
        for (int i = 0; i < 5; i++)
        {
            float pz = shoreZ + i * (jLen - 3f) / 4f;
            float wx = Lx(pz), wz = Lz(pz);
            float bed = MapImport.HeightAt(wx, wz) - at.Y + _sandLift * 0.5f;
            float hgt = Mathf.Max(0.6f, deckY - bed);
            foreach (float px in new[] { -1.15f, 1.15f })
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.20f, hgt, 0.20f) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.30f, 0.20f), Roughness = 1f },
                    Position = new Vector3(9.5f + px, bed + hgt * 0.5f, pz),
                });
        }
    }

    /// <summary>The whole village, centred on <paramref name="at"/>. The lane runs along local +Z with the shrine at the
    /// far end, so a camera standing at the near end of the lane looks down it at the shrine.</summary>
    public static Node3D Build(Vector3 at, float yaw, int seed = 20261217, bool fishing = false, string label = "Village")
    {
        LoadTextures();
        _groundY = at.Y;
        _rootPos = at;
        _rootYaw = yaw;
        var root = new Node3D { Name = label, Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        var rng = new System.Random(seed);
        float baseY = at.Y;
        float G(float gx, float gz) => MapImport.HeightAt(gx, gz) - baseY;
        // the lane, packed earth, following the ground
        // the ground the village stands on, then the lane over it
        // a fishing village's lane is trodden harder than its yards: it takes its own darker tone and two wheel ruts
        // on a plot that slopes down to the water the 2 m terrain mesh stands further above the sampled heights,
        // so the fishing village's ground and lane are lifted clear of it rather than letting the dark map ground poke through
        float lift0 = fishing ? 0.95f : 0f;
        _sandLift = lift0;
        var earth = fishing ? new Color(0.46f, 0.39f, 0.29f) : new Color(0.56f, 0.49f, 0.36f);
        Apron(root, fishing ? 22f : 34f, fishing ? 30f : 44f, new Color(0.52f, 0.47f, 0.34f), lift0);
        Strip(root, 0f, 0f, 6.8f, fishing ? 44f : 68f, earth, false, lift0);
        if (fishing)
        {
            var rut = new Color(0.54f, 0.47f, 0.36f);
            Strip(root, -1.15f, 0f, 0.8f, 44f, rut, false, lift0 + 0.02f);
            Strip(root, 1.15f, 0f, 0.8f, 44f, rut, false, lift0 + 0.02f);
            // the lane does not stop at the last house: a trodden track carries it on down to the water
            float cs0 = Mathf.Cos(yaw), sn0 = Mathf.Sin(yaw);
            _shoreZ = -1f;
            for (float z = 16f; z <= 240f; z += 2f)
                if (MapImport.HeightAt(at.X + z * sn0, at.Z + z * cs0) < MapImport.WaterY + 0.05f) { _shoreZ = z; break; }
            if (_shoreZ > 20f)
            {
                // earth from the yard's edge down to the sand, then sand along the waterline itself
                float sandZ = _shoreZ - 9f;
                float tLen = Mathf.Max(4f, sandZ - 14f);
                Strip(root, 0f, 14f + tLen * 0.5f, 4.6f, tLen, earth, false, lift0);
                Strip(root, -1.0f, 14f + tLen * 0.5f, 0.7f, tLen, rut, false, lift0 + 0.02f);
                Strip(root, 1.0f, 14f + tLen * 0.5f, 0.7f, tLen, rut, false, lift0 + 0.02f);
                // the sand is a band at the waterline, not a sheet out over the sea: it stops just past the
                // shoreline so the water is what the eye meets beyond it
                var sand = new Color(0.86f, 0.79f, 0.62f);
                Strip(root, 0f, sandZ + 1.5f, 16f, 19f, sand, true, lift0);
                Strip(root, 0f, sandZ - 11f, 11f, 9f, sand, true, lift0);
            }
            GD.Print($"OWSLANDMARK track label={label} shore={_shoreZ:F0}");
        }
        Strip(root, 0f, fishing ? 18f : 30f, fishing ? 26f : 36f, 12f, earth, true);
        Strip(root, 0f, fishing ? -20f : -33f, 16f, 14f, earth);
        for (int y2 = 0; y2 < (fishing ? 3 : 5); y2++)
        {
            Strip(root, -7.4f, -14f + y2 * 12f, 6.8f, 6.4f, earth);
            Strip(root, 7.4f, -14f + y2 * 12f, 6.8f, 6.4f, earth);
        }
        int idx = 0;
        foreach (float side in new[] { -1f, 1f })
        {
            for (int i = 0; i < (fishing ? 3 : 5); i++)
            {
                float z = (fishing ? -14f + i * 12f : -26f + i * 12.5f) + (float)(rng.NextDouble() - 0.5) * 3f;
                float x = side * (6.5f + (float)rng.NextDouble() * 2.5f);
                float w = 5.2f + (float)rng.NextDouble() * 2.6f;
                float d = 4.4f + (float)rng.NextDouble() * 1.8f;
                int floors = rng.Next(3) == 0 ? 2 : 1;
                bool thatch = rng.Next(3) == 0;
                var tint = idx % 3 == 0 ? new Color(0.92f, 0.86f, 0.74f)
                    : idx % 3 == 1 ? new Color(0.86f, 0.74f, 0.62f) : new Color(0.80f, 0.78f, 0.72f);
                var pos = new Vector3(x, G(at.X + x, at.Z + z), z);
                // the lane face (+Z of the house) turns toward the lane
                House(root, pos, side < 0 ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f, w, d, floors, thatch, tint);
                idx++;
            }
        }
        // a second row further back, so the cluster has depth; the fishing plot is only 55 m deep, so it does
        // without one rather than spilling into the coast road
        for (int i = 0; i < (fishing ? 0 : 4); i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float z = -18f + i * 15f;
            float x = side * (15f + (float)rng.NextDouble() * 5f);
            var pos = new Vector3(x, G(at.X + x, at.Z + z), z);
            House(root, pos, side < 0 ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f, 5.4f + (float)rng.NextDouble() * 2f,
                4.6f, rng.Next(4) == 0 ? 2 : 1, rng.Next(2) == 0, new Color(0.88f, 0.80f, 0.70f));
        }
        // the shrine at the head of the lane, facing back down it; a fishing village has its fish shed there instead
        if (fishing) FishShed(root, new Vector3(0f, G(at.X, at.Z - 20f), -20f), 0f);
        else Shrine(root, new Vector3(0f, G(at.X, at.Z - 33f), -33f), 0f);
        // well on the lane edge, water tank on the other side
        Well(root, new Vector3(4.4f, G(at.X + 4.4f, at.Z + 6f), 6f));
        WaterTank(root, new Vector3(-5.0f, G(at.X - 5.0f, at.Z - 6f), -6f));
        // cattle and a cart
        Cow(root, new Vector3(2.6f, G(at.X + 2.6f, at.Z - 4f), -4f), 0.5f, new Color(0.90f, 0.88f, 0.84f));
        Cow(root, new Vector3(3.6f, G(at.X + 3.6f, at.Z - 8f), -8f), 2.1f, new Color(0.72f, 0.66f, 0.58f));
        Cow(root, new Vector3(-2.8f, G(at.X - 2.8f, at.Z - 12f), -12f), 3.4f, new Color(0.62f, 0.44f, 0.28f), true);
        Cart(root, new Vector3(-2.2f, G(at.X - 2.2f, at.Z - 17f), -17f), 0.3f);
        // field edges out past the last house, or boats and drying racks at a fishing village
        if (fishing) Boats(root, at, rng);
        else Fields(root, new Vector3(0f, at.Y, 0f), 5, rng);
        // a few trees between the houses, on the village's own ground
        for (int t = 0; t < 10; t++)
        {
            float tx = (float)(rng.NextDouble() - 0.5) * (fishing ? 30f : 44f);
            float tz = fishing ? -18f + (float)rng.NextDouble() * 34f : -30f + (float)rng.NextDouble() * 66f;
            // keep the lane itself clear of trees, so the view down it is not blocked
            if (Mathf.Abs(tx) < 9f) continue;
            float gy = G(at.X + tx, at.Z + tz);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.30f, Height = 2.4f, RadialSegments = 8 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.26f, 0.18f), Roughness = 1f },
                Position = new Vector3(tx, gy + 1.2f, tz),
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 2.3f, Height = 3.6f, RadialSegments = 10, Rings = 5 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.42f, 0.20f), Roughness = 1f },
                Position = new Vector3(tx, gy + 3.4f, tz),
            });
        }
        GD.Print($"OWSLANDMARK village at=({at.X:F1},{at.Y:F1},{at.Z:F1}) yaw={yaw:F2}");
        return root;
    }
}
