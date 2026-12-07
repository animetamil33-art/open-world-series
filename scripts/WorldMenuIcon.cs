using Godot;
namespace OpenWorldSeries;
public partial class WorldMenuIcon:Control
{
 public int Kind;public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
 public override void _Draw(){DrawSetTransform(Size/2,0,Vector2.One*Mathf.Min(Size.X,Size.Y)/48);var white=new Color("f2fff8");
 if(Kind==0){DrawColoredPolygon(new[]{new Vector2(-21,-10),new Vector2(0,-21),new Vector2(21,-10),new Vector2(0,1)},new Color("98e535"));DrawColoredPolygon(new[]{new Vector2(-21,-10),new Vector2(0,1),new Vector2(0,23),new Vector2(-21,12)},new Color("a76a34"));DrawColoredPolygon(new[]{new Vector2(21,-10),new Vector2(0,1),new Vector2(0,23),new Vector2(21,12)},new Color("704425"));DrawPolyline(new[]{new Vector2(-21,-7),new Vector2(-12,-2),new Vector2(-12,2),new Vector2(-5,4),new Vector2(0,1),new Vector2(10,-4),new Vector2(10,1),new Vector2(21,-5)},new Color("4b9c20"),4,true);}
 if(Kind==1){DrawLine(new Vector2(-12,13),new Vector2(12,-13),white,8,true);DrawColoredPolygon(new[]{new Vector2(-17,19),new Vector2(-15,9),new Vector2(-7,16)},white);DrawLine(new Vector2(8,-18),new Vector2(17,-10),new Color("86bbc9"),3,true);}
 if(Kind==2)for(int j=-1;j<=1;j++)DrawCircle(new Vector2(0,j*13),4,white);
 }
}
