using Godot;
namespace OpenWorldSeries;
/// <summary>Original low-poly explorer. Shared real-time model for player and Gear.</summary>
public partial class ExplorerModel:Node3D
{
 public Node3D LeftArm,RightArm,LeftLeg,RightLeg,Head;public bool FirstPerson;public int VillagerOutfit;public float WalkPhase;public int MeshCount;
 StandardMaterial3D Mat(string c){return new StandardMaterial3D{AlbedoColor=new Color(c),Roughness=.95f};}
 MeshInstance3D Part(Node3D parent,Mesh mesh,Vector3 pos,StandardMaterial3D mat,bool head=false){var m=new MeshInstance3D{Mesh=mesh,Position=pos,MaterialOverride=mat,Layers=((head&&VillagerOutfit==0)||(FirstPerson&&(parent==this||((parent.Name=="LeftArm"||parent.Name=="RightArm")&&pos.Y>-.31f))))?2u:1u};parent.AddChild(m);MeshCount++;return m;}
 void Ball(Node3D p,Vector3 at,Vector3 scale,StandardMaterial3D mat,bool head=false){var m=Part(p,new SphereMesh{Radius=1,Height=2,RadialSegments=12,Rings=6},at,mat,head);m.Scale=scale;}
 void Box(Node3D p,Vector3 at,Vector3 size,StandardMaterial3D mat,bool head=false){Part(p,new BoxMesh{Size=size},at,mat,head);}
 void Taper(Node3D p,Vector3 at,float height,float top,float bottom,StandardMaterial3D mat,bool head=false){Part(p,new CylinderMesh{Height=height,TopRadius=top,BottomRadius=bottom,RadialSegments=10},at,mat,head);}
 Node3D Joint(string name,Vector3 pos){var n=new Node3D{Name=name,Position=pos};AddChild(n);return n;}
 void Spike(Vector3 root,Vector3 tip,float width,StandardMaterial3D mat){var mid=(root+tip)/2;var m=Part(Head,new CylinderMesh{TopRadius=0,BottomRadius=width,Height=root.DistanceTo(tip),RadialSegments=4},mid,mat,true);var direction=(tip-root).Normalized();m.Quaternion=new Quaternion(Vector3.Up,direction);}
 public override void _Ready(){
 var skin=Mat("f4c6a0");var shade=Mat("d59a79");var hair=Mat("2b2020");var hairLight=Mat("49312a");var coat=Mat("ac3030");var coatEdge=Mat("cc4940");var shirt=Mat("f4efdf");var pants=Mat("403c38");var leather=Mat("73523a");var boot=Mat("624430");var gold=Mat("e8bc65");var scarf=Mat("dc7755");var white=Mat("fffaf0");var eye=Mat("53b6bd");var dark=Mat("162a40");
 if(VillagerOutfit>0)
 {
   var cloth=Mat(VillagerOutfit==1?"d6c299":"638f8d"); var trim=Mat(VillagerOutfit==1?"94684a":"426262");
   Taper(this,new Vector3(0,1.02f,0),.46f,.21f,.195f,cloth);
   Box(this,new Vector3(0,.79f,0),new Vector3(.40f,.07f,.28f),trim);
   Head=Joint("Head",new Vector3(0,1.51f,0));
   Box(Head,Vector3.Zero,new Vector3(.30f,.34f,.28f),skin,true);
   Box(Head,new Vector3(0,.13f,.022f),new Vector3(.32f,.13f,.29f),hair,true);
   for(int side=-1;side<=1;side+=2)
      Box(Head,new Vector3(side*.066f,.022f,-.144f),new Vector3(.021f,.029f,.012f),dark,true);
   LeftArm=SimpleArm(-1);RightArm=SimpleArm(1);LeftLeg=SimpleLeg(-1);RightLeg=SimpleLeg(1);
   return;
   Node3D SimpleArm(int side){var j=Joint(side<0?"LeftArm":"RightArm",new Vector3(side*.23f,1.22f,0));Taper(j,new Vector3(0,-.12f,0),.31f,.085f,.073f,cloth);Taper(j,new Vector3(0,-.335f,0),.21f,.065f,.057f,skin);return j;}
   Node3D SimpleLeg(int side){var j=Joint(side<0?"LeftLeg":"RightLeg",new Vector3(side*.102f,.77f,0));Taper(j,new Vector3(0,-.27f,0),.55f,.086f,.065f,pants);Taper(j,new Vector3(0,-.61f,0),.22f,.073f,.073f,boot);Box(j,new Vector3(0,-.726f,-.045f),new Vector3(.15f,.10f,.23f),boot);return j;}
 }
 // Red-jacket explorer, original geometry guided by the supplied reference.
 Taper(this,new Vector3(0,1.04f,0),.51f,.245f,.21f,coat);Box(this,new Vector3(0,1.065f,-.246f),new Vector3(.16f,.43f,.026f),shirt);Box(this,new Vector3(0,.805f,-.015f),new Vector3(.44f,.065f,.32f),leather);Box(this,new Vector3(0,.81f,-.19f),new Vector3(.085f,.065f,.035f),gold);
 for(int i=-1;i<=1;i+=2){Box(this,new Vector3(i*.14f,1.16f,-.221f),new Vector3(.048f,.31f,.025f),leather);Box(this,new Vector3(i*.14f,1.15f,-.24f),new Vector3(.065f,.06f,.015f),gold);var collar=Part(this,new BoxMesh{Size=new Vector3(.105f,.17f,.05f)},new Vector3(i*.13f,1.285f,-.135f),coatEdge);collar.Rotation=new Vector3(0,0,i*.3f);}
 // Short open jacket hem, brown pack and rolled blanket.
 for(int i=-1;i<=1;i+=2){Box(this,new Vector3(i*.15f,.835f,0),new Vector3(.15f,.20f,.34f),coat);}
 Box(this,new Vector3(0,1.05f,.255f),new Vector3(.38f,.40f,.20f),leather);Ball(this,new Vector3(0,1.27f,.26f),new Vector3(.21f,.10f,.13f),leather);Box(this,new Vector3(0,1.01f,.373f),new Vector3(.29f,.18f,.055f),leather);
 for(int i=-1;i<=1;i+=2){Box(this,new Vector3(i*.115f,1.09f,.39f),new Vector3(.035f,.32f,.025f),boot);Box(this,new Vector3(i*.115f,1.06f,.408f),new Vector3(.05f,.045f,.012f),gold);Box(this,new Vector3(i*.24f,1.02f,.26f),new Vector3(.11f,.19f,.17f),leather);}
 var roll=Part(this,new CylinderMesh{TopRadius=.105f,BottomRadius=.105f,Height=.50f,RadialSegments=12},new Vector3(0,1.37f,.25f),Mat("b28c5a"));roll.Rotation=new Vector3(0,0,Mathf.Pi/2);
 for(int i=-1;i<=1;i+=2){var band=Part(this,new CylinderMesh{TopRadius=.11f,BottomRadius=.11f,Height=.035f,RadialSegments=12},new Vector3(i*.15f,1.37f,.25f),leather);band.Rotation=new Vector3(0,0,Mathf.Pi/2);var end=Part(this,new TorusMesh{InnerRadius=.048f,OuterRadius=.071f,Rings=12,RingSegments=8},new Vector3(i*.253f,1.37f,.25f),leather);end.Rotation=new Vector3(0,0,Mathf.Pi/2);}
 Head=Joint("Head",new Vector3(0,1.53f,0));Box(Head,new Vector3(0,-.02f,0),new Vector3(.39f,.43f,.34f),skin,true);
 // Hair: full cap over the skull, back and nape, short sides above the ears, and a fringe of swept locks.
 Box(Head,new Vector3(0,.175f,.0f),new Vector3(.415f,.115f,.365f),hair,true);Ball(Head,new Vector3(0,.215f,.01f),new Vector3(.225f,.085f,.195f),hairLight,true);
 Box(Head,new Vector3(0,-.01f,.19f),new Vector3(.415f,.40f,.07f),hair,true);Box(Head,new Vector3(0,.09f,.15f),new Vector3(.415f,.22f,.07f),hair,true);
 for(int side=-1;side<=1;side+=2)Box(Head,new Vector3(side*.205f,.095f,.02f),new Vector3(.04f,.19f,.33f),hair,true);
 Box(Head,new Vector3(0,.165f,-.182f),new Vector3(.415f,.085f,.03f),hair,true);
 for(int i=-1;i<=1;i+=2){Ball(Head,new Vector3(i*.201f,-.01f,0),new Vector3(.037f,.064f,.035f),shade,true);Ball(Head,new Vector3(i*.087f,.002f,-.177f),new Vector3(.024f,.045f,.009f),dark,true);Ball(Head,new Vector3(i*.087f+i*.007f,.022f,-.186f),new Vector3(.009f,.012f,.004f),white,true);var brow=Part(Head,new BoxMesh{Size=new Vector3(.085f,.024f,.018f)},new Vector3(i*.087f,.072f,-.18f),hair,true);brow.Rotation=new Vector3(0,0,i*-.1f);}

 Ball(Head,new Vector3(0,-.055f,-.179f),new Vector3(.023f,.029f,.026f),skin,true);Box(Head,new Vector3(0,-.127f,-.176f),new Vector3(.061f,.009f,.012f),shade,true);
 Spike(new Vector3(-.17f,.19f,-.15f),new Vector3(-.19f,.085f,-.19f),.07f,hair);Spike(new Vector3(-.09f,.19f,-.16f),new Vector3(-.10f,.10f,-.205f),.075f,hairLight);Spike(new Vector3(0f,.19f,-.16f),new Vector3(.02f,.115f,-.205f),.07f,hair);Spike(new Vector3(.09f,.19f,-.16f),new Vector3(.12f,.10f,-.205f),.075f,hairLight);Spike(new Vector3(.17f,.19f,-.15f),new Vector3(.195f,.085f,-.19f),.07f,hair);
 Spike(new Vector3(-.08f,.24f,-.02f),new Vector3(-.13f,.35f,-.03f),.08f,hair);Spike(new Vector3(.02f,.25f,-.04f),new Vector3(.05f,.37f,-.07f),.085f,hairLight);Spike(new Vector3(.10f,.24f,0f),new Vector3(.17f,.34f,.02f),.08f,hair);
 LeftArm=Arm(-1);RightArm=Arm(1);LeftLeg=Leg(-1);RightLeg=Leg(1);
 Node3D Arm(int side){var joint=Joint(side<0?"LeftArm":"RightArm",new Vector3(side*.29f,1.23f,0));Ball(joint,new Vector3(0,-.03f,0),new Vector3(.118f,.13f,.12f),coatEdge);Taper(joint,new Vector3(side*.028f,-.17f,0),.28f,.09f,.075f,coat);Taper(joint,new Vector3(side*.045f,-.34f,-.01f),.15f,.071f,.064f,skin);Taper(joint,new Vector3(side*.035f,-.28f,0),.085f,.103f,.10f,coatEdge);Taper(joint,new Vector3(side*.045f,-.435f,-.01f),.07f,.075f,.072f,dark);Ball(joint,new Vector3(side*.045f,-.49f,-.01f),new Vector3(.068f,.09f,.075f),dark);Ball(joint,new Vector3(side*.045f,-.55f,-.025f),new Vector3(.06f,.032f,.055f),skin);return joint;}
 Node3D Leg(int side){var joint=Joint(side<0?"LeftLeg":"RightLeg",new Vector3(side*.115f,.78f,0));Taper(joint,new Vector3(0,-.18f,0),.38f,.102f,.077f,pants);Taper(joint,new Vector3(0,-.47f,0),.25f,.079f,.073f,pants);Box(joint,new Vector3(side*.09f,-.20f,.005f),new Vector3(.08f,.19f,.17f),leather);Box(joint,new Vector3(side*.10f,-.13f,-.005f),new Vector3(.085f,.045f,.18f),boot);Taper(joint,new Vector3(0,-.60f,0),.20f,.088f,.086f,boot);Box(joint,new Vector3(0,-.53f,-.005f),new Vector3(.18f,.045f,.18f),leather);Ball(joint,new Vector3(0,-.725f,-.055f),new Vector3(.095f,.07f,.155f),boot);for(int j=0;j<3;j++)Box(joint,new Vector3(0,-.56f-j*.045f,-.091f),new Vector3(.10f,.015f,.02f),gold);return joint;}
 }
 public void Animate(float dt,float speed,bool grounded,bool active){if(!active)return;WalkPhase+=dt*(3+speed*2.2f);float swing=Mathf.Sin(WalkPhase)*Mathf.Clamp(speed/WorldSettings.MoveSpeed,0,1)*.65f;LeftLeg.Rotation=new Vector3(grounded?swing:-.25f,0,0);RightLeg.Rotation=new Vector3(grounded?-swing:.2f,0,0);LeftArm.Rotation=new Vector3(-swing*.6f,0,-.06f);RightArm.Rotation=new Vector3(swing*.6f,0,.06f);}
}
