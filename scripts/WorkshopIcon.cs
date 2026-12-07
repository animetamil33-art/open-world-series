using Godot;
namespace OpenWorldSeries;
public partial class WorkshopIcon:Control
{
 public int Kind;public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;Resized+=QueueRedraw;}
 public override void _Draw(){DrawSetTransform(Size/2,0,Vector2.One*Mathf.Min(Size.X,Size.Y)/48);var ink=new Color("efffff");var fill=new Color("63b8bb");
 if(Kind==0){DrawStyleBox(InventoryPanel.Style("63b8bb","efffff",7),new Rect2(-16,-13,32,34));DrawArc(new Vector2(0,-12),10,Mathf.Pi,Mathf.Tau,20,ink,3,true);DrawLine(new Vector2(-15,-2),new Vector2(15,-2),ink,2,true);DrawRect(new Rect2(-4,-6,8,10),ink);}
 if(Kind==1){DrawLine(new Vector2(-15,15),new Vector2(12,-15),ink,6,true);DrawColoredPolygon(new[]{new Vector2(0,-17),new Vector2(10,-24),new Vector2(24,-9),new Vector2(16,-2)},ink);DrawLine(new Vector2(-18,-17),new Vector2(17,18),new Color("e58b70"),4,true);}
 if(Kind==2){DrawColoredPolygon(new[]{new Vector2(-19,-15),new Vector2(-3,-19),new Vector2(0,-13),new Vector2(3,-19),new Vector2(19,-15),new Vector2(19,18),new Vector2(0,14),new Vector2(-19,18)},ink);DrawLine(new Vector2(0,-13),new Vector2(0,13),fill,2,true);}
 if(Kind==3){DrawArc(Vector2.Zero,17,0,Mathf.Tau,40,ink,4,true);for(int i=0;i<8;i++){float a=i*Mathf.Tau/8;DrawLine(Vector2.FromAngle(a)*16,Vector2.FromAngle(a)*23,ink,6,true);}DrawCircle(Vector2.Zero,6,ink);}
 }
}
