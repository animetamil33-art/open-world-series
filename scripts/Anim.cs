using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Animation style for the game: "snappy cartoon". Fast attacks, overshoot on
/// the way out (OutBack / elastic), decaying wobble for follow-through, and
/// small shrinking particle puffs instead of realistic smoke.
/// </summary>
public static class Anim
{
    public static float OutCubic(float t) { t = Mathf.Clamp(t, 0f, 1f); float u = 1f - t; return 1f - u * u * u; }

    public static float OutBack(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    public static float OutElastic(float t)
    {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        const float c4 = Mathf.Pi * 2f / 3f;
        return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * c4) + 1f;
    }

    /// <summary>Frame-rate independent smoothing toward a target.</summary>
    public static float Damp(float cur, float target, float rate, float dt)
        => Mathf.Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));

    /// <summary>Decaying spring wobble. k = progress 0..1, returns about -1..1.</summary>
    public static float Wobble(float k, float cycles = 2.5f)
    {
        k = Mathf.Clamp(k, 0f, 1f);
        float d = 1f - k;
        return Mathf.Sin(k * Mathf.Pi * 2f * cycles) * d * d;
    }
}

/// <summary>Small one-shot effects: chips, dust, splashes, ripples, embers, UI pops.</summary>
public static class Fx
{
    private static Curve ShrinkCurve()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 1f));
        c.AddPoint(new Vector2(1f, 0f));
        return c;
    }

    public static void Burst(Node parent, Vector3 pos, Color col, int count = 14, float speed = 4f,
        float size = 0.09f, float life = 0.7f, Vector3? dir = null, float spread = 70f, float gravity = -12f)
    {
        if (parent == null || !parent.IsInsideTree()) return;
        var p = new CpuParticles3D
        {
            Amount = count,
            Lifetime = life,
            OneShot = true,
            Explosiveness = 1f,
            Emitting = false,
            Direction = dir ?? Vector3.Up,
            Spread = spread,
            InitialVelocityMin = speed * 0.5f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0, gravity, 0),
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.3f,
            ScaleAmountCurve = ShrinkCurve(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh
            {
                Size = new Vector3(size, size, size),
                Material = new StandardMaterial3D { AlbedoColor = col, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            },
        };
        parent.AddChild(p);
        p.GlobalPosition = pos;
        p.Emitting = true;
        p.GetTree().CreateTimer(life + 0.4).Timeout += p.QueueFree;
    }

    /// <summary>Expanding, fading ring on the water surface.</summary>
    public static void Ripple(Node parent, Vector3 pos, float radius = 1.2f, float duration = 0.8f, float thicknessScale = 1f)
    {
        if (parent == null || !parent.IsInsideTree()) return;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 1f, 1f, 0.6f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var m = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 24, RingSegments = 4 },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(m);
        m.GlobalPosition = pos;
        m.Scale = new Vector3(0.15f, thicknessScale, 0.15f);
        var tw = m.CreateTween();
        tw.SetParallel(true);
        tw.TweenProperty(m, "scale", new Vector3(radius, thicknessScale, radius), duration).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(mat, "albedo_color:a", 0f, duration);
        tw.Chain().TweenCallback(Callable.From(m.QueueFree));
    }

    /// <summary>Continuous rising sparks, used on the campfire.</summary>
    public static void Embers(Node3D parent, Vector3 localPos)
    {
        var p = new CpuParticles3D
        {
            Amount = 18,
            Lifetime = 1.6f,
            Direction = Vector3.Up,
            Spread = 22f,
            InitialVelocityMin = 0.8f,
            InitialVelocityMax = 2.0f,
            Gravity = new Vector3(0, 0.4f, 0),
            ScaleAmountCurve = ShrinkCurve(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = localPos,
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.06f, 0.06f, 0.06f),
                Material = new StandardMaterial3D { AlbedoColor = new Color("ffab3d"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            },
        };
        parent.AddChild(p);
        p.Emitting = true;
    }

    /// <summary>UI pop: starts small/large and springs to normal size with overshoot.</summary>
    public static void Pop(Control c, float from = 0.6f, float dur = 0.35f)
    {
        if (c == null || !c.IsInsideTree()) return;
        c.PivotOffset = c.Size / 2f;
        c.Scale = new Vector2(from, from);
        var tw = c.CreateTween();
        tw.TweenProperty(c, "scale", Vector2.One, dur).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Squash on press, springy release. Used for the HUD buttons.</summary>
    public static void PressSquash(Button b)
    {
        b.PivotOffset = b.CustomMinimumSize / 2f;
        b.ButtonDown += () =>
        {
            var tw = b.CreateTween();
            tw.TweenProperty(b, "scale", new Vector2(0.86f, 0.86f), 0.06);
        };
        b.ButtonUp += () =>
        {
            var tw = b.CreateTween();
            tw.TweenProperty(b, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        };
    }
}
