using Godot;
namespace OpenWorldSeries;
public partial class PauseCornerArt:Control
{
 public Control Panel;
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);Resized+=QueueRedraw;Panel.Resized+=QueueRedraw;}
 public override void _Draw(){if(Panel==null)return;DrawSetTransform(Panel.GlobalPosition);var area=Panel.Size;for(int side=0;side<2;side++){float x=side==0?20:area.X-20;float y=area.Y-15;float d=side==0?1:-1;DrawRect(new Rect2(x-3,y-44,6,36),new Color("725338"));for(int k=0;k<3;k++){float yy=y-70+k*15;float w=10+k*4;DrawColoredPolygon(new[]{new Vector2(x,yy-13),new Vector2(x-w,yy+13),new Vector2(x+w,yy+13)},new Color(k%2==0?"388d33":"246d31"));}DrawColoredPolygon(new[]{new Vector2(x-d*10,y),new Vector2(x+d*4,y-15),new Vector2(x+d*24,y-13),new Vector2(x+d*37,y),new Vector2(x+d*24,y+6)},new Color("939b8c"));DrawColoredPolygon(new[]{new Vector2(x+d*4,y-15),new Vector2(x+d*24,y-13),new Vector2(x+d*16,y-4),new Vector2(x-d*5,y)},new Color("c4c9a7"));}}
}
