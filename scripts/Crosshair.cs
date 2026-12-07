using Godot;

namespace OpenWorldSeries;

/// <summary>
/// Animated crosshair. Four ticks plus a dot with a dark outline so it reads on
/// sky, grass and water. The ticks spread while moving or airborne, snap in and
/// turn green with a pulsing ring when a tree is in chopping reach, and flash an
/// orange hit marker when a chop lands.
/// </summary>
public partial class Crosshair : Control
{
    public bool Target;        // set each frame by Main: a tree is in reach
    public float MoveSpread;   // extra gap in pixels from movement

    private float _gap = 7f, _kick, _hit, _t, _targetBlend;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.Center);
        Size = Vector2.Zero;
    }

    public void Kick(float px) => _kick = Mathf.Max(_kick, px);

    public void Hit()
    {
        _hit = 1f;
        _kick = Mathf.Max(_kick, 9f);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        // Centre on the camera's aim point (viewport centre) each frame. The anchor preset set in
        // _Ready resolves against a zero-size parent and left the reticle at the top-left corner.
        if (GetParent() is Control pc) Position = GetViewportRect().Size / 2f - pc.GlobalPosition;
        _t += dt;
        _kick = Anim.Damp(_kick, 0f, 9f, dt);
        _hit = Mathf.Max(0f, _hit - dt * 3.5f);
        _targetBlend = Anim.Damp(_targetBlend, Target ? 1f : 0f, 14f, dt);
        float want = 6f + MoveSpread + _kick - 2.5f * _targetBlend;
        _gap = Anim.Damp(_gap, want, 16f, dt);
        QueueRedraw();
    }

    public override void _Draw()
    {
        Color baseCol = new Color(1f, 1f, 1f, 0.9f).Lerp(new Color(0.55f, 1f, 0.45f, 1f), _targetBlend);
        Color shadow = new Color(0f, 0f, 0f, 0.55f);
        float len = 9f + 3f * _targetBlend;
        float g = _gap;
        Vector2[] dirs = { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right };

        foreach (var d in dirs) DrawLine(d * g, d * (g + len), shadow, 4f, true);
        foreach (var d in dirs) DrawLine(d * g, d * (g + len), baseCol, 2f, true);
        DrawCircle(Vector2.Zero, 2.6f, shadow);
        DrawCircle(Vector2.Zero, 1.5f, baseCol);

        if (_targetBlend > 0.02f)
        {
            float r = g + len + 7f + Mathf.Sin(_t * 6f) * 1.2f;
            DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 40,
                new Color(baseCol.R, baseCol.G, baseCol.B, 0.45f * _targetBlend), 1.5f, true);
        }

        if (_hit > 0.01f)
        {
            float s = 8f + (1f - _hit) * 10f;
            var hc = new Color(1f, 0.62f, 0.2f, _hit);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var dd = new Vector2(sx, sy);
                    DrawLine(dd * s * 0.45f, dd * s, hc, 2.5f, true);
                }
        }
    }
}
