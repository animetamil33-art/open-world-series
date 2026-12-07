using Godot;
namespace OpenWorldSeries;
/// <summary>Noninteractive appearance labels, not equipment controls.</summary>
public partial class OutfitIcon:Control
{
 public int Kind;public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
 public override void _Draw(){DrawSetTransform(Size/2,0,Vector2.One*Mathf.Min(Size.X,Size.Y)/40);var c=new Color("e5fcf7");
 if(Kind==0){DrawArc(new Vector2(0,-4),12,Mathf.Pi,Mathf.Tau,20,c,4,true);DrawLine(new Vector2(-14,-2),new Vector2(14,-2),c,4,true);DrawPolyline(new[]{new Vector2(-11,2),new Vector2(-8,13),new Vector2(8,13),new Vector2(11,2)},c,3,true);}
 if(Kind==1)DrawColoredPolygon(new[]{new Vector2(-6,-14),new Vector2(-15,-11),new Vector2(-19,0),new Vector2(-10,4),new Vector2(-8,-2),new Vector2(-8,16),new Vector2(8,16),new Vector2(8,-2),new Vector2(10,4),new Vector2(19,0),new Vector2(15,-11),new Vector2(6,-14),new Vector2(4,-8),new Vector2(-4,-8)},c);
 if(Kind==2)DrawPolyline(new[]{new Vector2(-10,-15),new Vector2(-12,16),new Vector2(-3,16),new Vector2(0,-1),new Vector2(3,16),new Vector2(12,16),new Vector2(10,-15),new Vector2(-10,-15)},c,3,true);
 if(Kind==3){for(int i=-1;i<=1;i+=2)DrawColoredPolygon(new[]{new Vector2(i*2,-14),new Vector2(i*12,-14),new Vector2(i*12,5),new Vector2(i*18,9),new Vector2(i*18,16),new Vector2(i*2,16)},c);}
 if(Kind==4){DrawRect(new Rect2(-13,-10,26,29),c,false,3);DrawArc(new Vector2(0,-10),7,Mathf.Pi,Mathf.Tau,16,c,3,true);DrawRect(new Rect2(-7,4,14,9),c,false,2);}
 }
}
