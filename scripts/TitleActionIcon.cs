using Godot;
namespace OpenWorldSeries;
public partial class TitleActionIcon:Control
{
 public int Kind;public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;}
 public override void _Draw(){var c=new Color("f5fff1");DrawSetTransform(Size/2,0,Vector2.One*Size.X/40);
 if(Kind==0)DrawColoredPolygon(new[]{new Vector2(-10,-16),new Vector2(17,0),new Vector2(-10,16)},c);
 if(Kind==1){DrawArc(Vector2.Zero,12,0,Mathf.Tau,32,c,7,true);for(int i=0;i<8;i++){float a=i*Mathf.Tau/8;DrawLine(Vector2.FromAngle(a)*12,Vector2.FromAngle(a)*19,c,6,true);}}
 if(Kind==2){DrawPolyline(new[]{new Vector2(2,-16),new Vector2(-14,-16),new Vector2(-14,16),new Vector2(2,16)},c,4,true);DrawLine(new Vector2(-5,0),new Vector2(17,0),c,4,true);DrawPolyline(new[]{new Vector2(8,-9),new Vector2(18,0),new Vector2(8,9)},c,4,true);}
 if(Kind==3)DrawPolyline(new[]{new Vector2(5,-12),new Vector2(-8,0),new Vector2(5,12)},c,4,true);
 if(Kind==4){DrawRect(new Rect2(-16,-16,32,32),c,false,3);DrawLine(new Vector2(-10,0),new Vector2(10,0),c,4,true);DrawLine(new Vector2(0,-10),new Vector2(0,10),c,4,true);}

 if(Kind==5){DrawRect(new Rect2(-15,-17,30,34),c,false,3);DrawRect(new Rect2(-8,-16,17,12),c,false,3);DrawRect(new Rect2(-8,5,16,11),c,false,3);}
 if(Kind==6){DrawArc(Vector2.Zero,18,0,Mathf.Tau,40,c,3,true);DrawRect(new Rect2(-7,-10,5,20),c);DrawRect(new Rect2(3,-10,5,20),c);}

 }
}

public partial class TitleButtonSheen:Control
{
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);Resized+=QueueRedraw;}
 public override void _Draw(){
  // Restrained top glint and fine brushed grain keep the fill readable.
  DrawLine(new Vector2(23,7),new Vector2(Size.X-23,7),new Color(1,1,1,.28f),2,true);
  DrawLine(new Vector2(23,Size.Y-7),new Vector2(Size.X-23,Size.Y-7),new Color(0,0,0,.22f),2,true);
  for(int j=0;j<6;j++)DrawLine(new Vector2(18,13+j*7),new Vector2(Size.X-18,13+j*7),new Color(1,1,1,.025f),1,true);
 }
}
