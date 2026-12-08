using Godot;
namespace OpenWorldSeries;
/// <summary>Small health bar, top left. Hidden in creative mode. Flashes red when a bare-hand hit hurts.</summary>
public partial class HealthBar:Control
{
 public float Fraction=1f;float _flash;
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;Position=new Vector2(22,18);Size=new Vector2(230,26);}
 public void Flash(){_flash=1f;}
 public override void _Process(double delta){if(_flash>0)_flash=Mathf.Max(0,_flash-(float)delta*2.5f);if(Visible)QueueRedraw();}
 public override void _Draw()
 {
  DrawStyleBox(new StyleBoxFlat{BgColor=new Color(0,0.05f,0.08f,0.6f),CornerRadiusTopLeft=9,CornerRadiusTopRight=9,CornerRadiusBottomLeft=9,CornerRadiusBottomRight=9},new Rect2(0,0,Size.X,Size.Y));
  // heart
  var hc=new Vector2(15,13);var heart=new Color(0.93f,0.27f,0.3f);DrawCircle(hc+new Vector2(-3.2f,-2),4.2f,heart);DrawCircle(hc+new Vector2(3.2f,-2),4.2f,heart);DrawColoredPolygon(new[]{hc+new Vector2(-7.2f,-0.6f),hc+new Vector2(7.2f,-0.6f),hc+new Vector2(0,8)},heart);
  float w=Size.X-38;var bar=new Rect2(30,7,w,12);
  DrawRect(bar,new Color(0.18f,0.08f,0.1f,0.9f));
  var col=Fraction>0.4f?new Color(0.36f,0.82f,0.36f):Fraction>0.2f?new Color(0.95f,0.7f,0.2f):new Color(0.9f,0.25f,0.25f);
  col=col.Lerp(new Color(1,0.3f,0.3f),_flash*0.7f);
  DrawRect(new Rect2(bar.Position,new Vector2(w*Mathf.Clamp(Fraction,0,1),12)),col);
  DrawRect(new Rect2(bar.Position,new Vector2(w*Mathf.Clamp(Fraction,0,1),4)),new Color(1,1,1,0.18f));
  DrawRect(bar,new Color(1,1,1,0.35f),false,1f);
 }
}
