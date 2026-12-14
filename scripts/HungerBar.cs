using Godot;
namespace OpenWorldSeries;
/// <summary>b134: hunger bar under the health bar. Hidden in creative mode, where hunger is off.</summary>
public partial class HungerBar:Control
{
    public float Fraction = 1f; float _flash;
    public override void _Ready(){ MouseFilter = MouseFilterEnum.Ignore; Position = new Vector2(22, 50); Size = new Vector2(230, 26); }
    public void Flash(){ _flash = 1f; }
    public override void _Process(double delta){ if (_flash > 0) _flash = Mathf.Max(0, _flash - (float)delta * 2.5f); if (Visible) QueueRedraw(); }
    public override void _Draw()
    {
        DrawStyleBox(new StyleBoxFlat{ BgColor = new Color(0,0.05f,0.08f,0.6f), CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9 }, new Rect2(0,0,Size.X,Size.Y));
        var c = new Vector2(15,13);
        var meat = new Color(0.78f,0.42f,0.28f);
        DrawCircle(c + new Vector2(-2.6f,-2.2f), 4.4f, meat);
        DrawCircle(c + new Vector2(2.6f,-0.4f), 3.8f, meat);
        DrawLine(c + new Vector2(1.4f, 1.6f), c + new Vector2(6.2f, 7.2f), new Color(0.93f,0.9f,0.82f), 2.4f, true);
        float w = Size.X - 38; var bar = new Rect2(30,7,w,12);
        DrawRect(bar, new Color(0.16f,0.1f,0.05f,0.9f));
        var col = Fraction > 0.4f ? new Color(0.95f,0.72f,0.28f) : Fraction > 0.18f ? new Color(0.95f,0.55f,0.2f) : new Color(0.9f,0.3f,0.22f);
        col = col.Lerp(new Color(1,0.4f,0.3f), _flash * 0.7f);
        DrawRect(new Rect2(bar.Position, new Vector2(w*Mathf.Clamp(Fraction,0,1),12)), col);
        DrawRect(new Rect2(bar.Position, new Vector2(w*Mathf.Clamp(Fraction,0,1),4)), new Color(1,1,1,0.18f));
        DrawRect(bar, new Color(1,1,1,0.35f), false, 1f);
    }
}
