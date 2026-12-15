using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
namespace OpenWorldSeries;
/// <summary>Wood house building: floor, wall, doorway wall and roof pieces on a 3 m grid. Pieces cost wood and sticks (free in Creative).</summary>
public partial class BuildSystem:Node3D
{
 public Main Game;
 public const float Cell=3f,WallH=2.6f;public const int MaxPieces=300;
 public const int Floor=0,Wall=1,Doorway=2,Roof=3,Window=4,Stairs=5,Door=6;
 public static readonly string[] Names={"Floor","Wall","Doorway","Roof","Window","Stairs","Door"};
 public static readonly int[] WoodCost={4,3,4,4,3,6,5},StickCost={2,2,3,3,2,4,3};
 public static readonly int[] UiOrder={1,4,2,6,0,5,3};
 public const int MaxLevel=2;
 public class Piece{public int T,Ix,Iz,R,L;public string Key;public Node3D Node;public Node3D Pivot;public StaticBody3D LeafBody;public bool Open;}
 readonly Dictionary<string,Piece> _pieces=new();
 public int Count=>_pieces.Count;
 /// <summary>Generator 7 rebase: piece grid indices are local, so shifting the origin by a whole number
 /// of 3 m cells re-keys every piece and moves its node by the same amount. The build itself is unchanged.</summary>
 public void Rebase(int cx,int cz)
 {
  if(cx==0&&cz==0)return;
  var d=new Vector3(cx*Cell,0f,cz*Cell);
  var pieces=new Dictionary<string,Piece>(_pieces.Count);var walk=new Dictionary<(int,int,int),Piece>();
  foreach(var p in _pieces.Values)
  {
   p.Ix-=cx;p.Iz-=cz;p.Key=Canon(p.T,p.Ix,p.Iz,p.R,p.L);pieces[p.Key]=p;
   if(p.Node!=null&&GodotObject.IsInstanceValid(p.Node))p.Node.Position-=d;
   if(p.T==Stairs||(p.T==Floor&&p.L>0))walk[(p.Ix,p.Iz,p.L)]=p;
  }
  _pieces.Clear();foreach(var kv in pieces)_pieces[kv.Key]=kv.Value;
  _walk.Clear();foreach(var kv in walk)_walk[kv.Key]=kv.Value;
  _lvl.Clear();
  if(_ghost!=null&&GodotObject.IsInstanceValid(_ghost))_ghost.QueueFree();
  _ghost=null;_ghostKey="";Target=null;TargetKey="";
 }
 public bool Active;public int Selected=1;
 public int Level;public Button BuildBtn,LevelBtn;public Control Panel;Label _info;Button[] _sel=new Button[7];
 Node3D _ghost;string _ghostKey="";int _gT=-1;public Piece Target;public string TargetKey="";public int TargetR;public bool TargetFree;
 static StandardMaterial3D _mat,_ghostMat;
 static StandardMaterial3D Mat(){return _mat??=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1f,Metallic=0f,MetallicSpecular=0f,AlbedoColor=Colors.White};}
 static StandardMaterial3D GhostMat(){return _ghostMat??=new StandardMaterial3D{VertexColorUseAsAlbedo=true,Roughness=1f,MetallicSpecular=0f,Transparency=BaseMaterial3D.TransparencyEnum.Alpha,ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,CullMode=BaseMaterial3D.CullModeEnum.Disabled};}
 static float H(float x,float z)=>TerrainNoise.HeightAtFar(x,z);
 // ---- geometry ----
 static void Box(SurfaceTool st,Vector3 c,Vector3 s,Color col)
 {
  var h=s/2;Vector3[] n={Vector3.Right,Vector3.Left,Vector3.Up,Vector3.Down,Vector3.Back,Vector3.Forward};
  for(int f=0;f<6;f++)
  {
   var nn=n[f];var u=Math.Abs(nn.Y)>.5f?Vector3.Right:Vector3.Up;if(Math.Abs(nn.Y)>.5f&&false)u=Vector3.Right;
   var a=nn.Cross(u).Normalized();var b=nn.Cross(a).Normalized();
   if(Math.Abs(nn.X)>.5f){a=Vector3.Up;b=Vector3.Back;}else if(Math.Abs(nn.Y)>.5f){a=Vector3.Right;b=Vector3.Back;}else{a=Vector3.Right;b=Vector3.Up;}
   Vector3 P(float i,float j)=>c+new Vector3(nn.X*h.X,nn.Y*h.Y,nn.Z*h.Z)+a*(i*(a.Abs()*h).Length())+b*(j*(b.Abs()*h).Length());
   var v0=P(-1,-1);var v1=P(1,-1);var v2=P(1,1);var v3=P(-1,1);
   float shade=nn.Y>.5f?1.06f:nn.Y<-.5f?.7f:Math.Abs(nn.X)>.5f?.88f:.96f;var cc=new Color(col.R*shade,col.G*shade,col.B*shade);
   Vector3[] tri={v0,v1,v2,v0,v2,v3};
   for(int t=0;t<2;t++){var q=tri.Skip(t*3).Take(3).ToArray();if((q[1]-q[0]).Cross(q[2]-q[0]).Dot(nn)>0){(q[1],q[2])=(q[2],q[1]);}foreach(var p in q){st.SetColor(cc);st.SetNormal(nn);st.AddVertex(p);}}
  }
 }
static readonly Color Skirt=new("6b4a2c"),PlankA=new("b98a56"),PlankB=new("a97c4b"),Post=new("7a5230"),FloorA=new("a9794a"),FloorB=new("9b6c40"),RoofA=new("86523a"),RoofB=new("6f4229"),Beam=new("5a3a22");
 /// <summary>Builds mesh and collider boxes (center,size) in piece-local space. low = how far below the base the ground reaches.</summary>
 public static ArrayMesh MakeMesh(int type,float low,List<(Vector3,Vector3)> cols,bool leaf=false)
 {
  var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
  if(type==Floor)
  {
   Box(st,new Vector3(0,-low/2-.0f,0),new Vector3(Cell,low,Cell),Skirt);
   for(int i=0;i<6;i++)Box(st,new Vector3(-1.25f+i*.5f,.06f,0),new Vector3(.46f,.12f,Cell-.04f),i%2==0?FloorA:FloorB);
  }
  else if(type==Wall||type==Doorway||type==Window||type==Door)
  {
   if(low>0.01f)Box(st,new Vector3(0,-low/2,0),new Vector3(Cell,low,.26f),Skirt);
   float th=.24f;
   void Span(float x0,float x1,float y0,float y1)
   {
    int n=Math.Max(1,(int)Math.Round((y1-y0)/.4f));float bh=(y1-y0)/n;
    for(int i=0;i<n;i++)Box(st,new Vector3((x0+x1)/2,y0+bh*(i+.5f),0),new Vector3(x1-x0,bh-.03f,th),i%2==0?PlankA:PlankB);
    Box(st,new Vector3((x0+x1)/2,(y0+y1)/2,0),new Vector3(x1-x0-.04f,y1-y0-.02f,th-.06f),Skirt);
   }
   if(type==Wall){Span(-1.5f,1.5f,0,WallH);cols.Add((new Vector3(0,WallH/2-low/2,0),new Vector3(Cell,WallH+low,.26f)));}
   else if(type==Window)
   {
    Span(-1.5f,1.5f,0,1f);Span(-1.5f,1.5f,2f,WallH);Span(-1.5f,-.5f,1f,2f);Span(.5f,1.5f,1f,2f);
    Box(st,new Vector3(-.5f,1.5f,0),new Vector3(.1f,1.1f,th+.04f),Post);Box(st,new Vector3(.5f,1.5f,0),new Vector3(.1f,1.1f,th+.04f),Post);Box(st,new Vector3(0,1.0f,0),new Vector3(1.1f,.1f,th+.1f),Post);Box(st,new Vector3(0,2.0f,0),new Vector3(1.1f,.1f,th+.04f),Post);
    cols.Add((new Vector3(0,.5f-low/2,0),new Vector3(Cell,1f+low,.26f)));cols.Add((new Vector3(0,2.3f,0),new Vector3(Cell,.6f,.26f)));cols.Add((new Vector3(-1f,1.5f,0),new Vector3(1f,1f,.26f)));cols.Add((new Vector3(1f,1.5f,0),new Vector3(1f,1f,.26f)));
   }
   else
   {
    Span(-1.5f,-.55f,0,WallH);Span(.55f,1.5f,0,WallH);Span(-.55f,.55f,2.05f,WallH);
    Box(st,new Vector3(-.55f,1.025f,0),new Vector3(.12f,2.05f,th+.04f),Post);Box(st,new Vector3(.55f,1.025f,0),new Vector3(.12f,2.05f,th+.04f),Post);Box(st,new Vector3(0,2.05f,0),new Vector3(1.22f,.1f,th+.04f),Post);
    cols.Add((new Vector3(-1.025f,WallH/2-low/2,0),new Vector3(.95f,WallH+low,.26f)));cols.Add((new Vector3(1.025f,WallH/2-low/2,0),new Vector3(.95f,WallH+low,.26f)));cols.Add((new Vector3(0,2.3f+.2f,0),new Vector3(1.1f,.55f,.26f)));
    if(type==Door&&leaf)AddLeaf(st,Vector3.Zero);
   }
   Box(st,new Vector3(-1.44f,WallH/2,0),new Vector3(.14f,WallH+.1f,th+.06f),Post);Box(st,new Vector3(1.44f,WallH/2,0),new Vector3(.14f,WallH+.1f,th+.06f),Post);
  }
  else if(type==Stairs)
  {
   float rise=WallH+.12f,stepH=rise/8f,run=Cell/8f;
   for(int i=0;i<8;i++){float top=(i+1)*stepH;float zc=1.5f-(i+.5f)*run;Box(st,new Vector3(0,(top-low)/2,zc),new Vector3(Cell-.1f,top+low,run),Skirt);Box(st,new Vector3(0,top-.03f,zc),new Vector3(Cell-.1f,.06f,run-.02f),i%2==0?FloorA:FloorB);}
   Box(st,new Vector3(-1.45f,rise/2,0),new Vector3(.1f,rise,Cell),Post);Box(st,new Vector3(1.45f,rise/2,0),new Vector3(.1f,rise,Cell),Post);
  }
  else
  {
   for(int i=0;i<4;i++)Box(st,new Vector3(-1.2f+i*.8f,-.06f,0),new Vector3(.14f,.12f,Cell),Beam);
   for(int i=0;i<6;i++)Box(st,new Vector3(-1.5f+i*.6f+.3f,.1f,0),new Vector3(.57f,.22f,Cell+.6f),i%2==0?RoofA:RoofB);
  }
  var mesh=st.Commit();mesh.SurfaceSetMaterial(0,Mat());return mesh;
 }
 /// <summary>Door leaf, hinge at local x = -0.55, spanning to +0.55.</summary>
 static void AddLeaf(SurfaceTool st,Vector3 pivotOffset)
 {
  for(int i=0;i<4;i++)Box(st,pivotOffset+new Vector3(-.55f+.14f+i*.275f,1.0f,0),new Vector3(.26f,2.0f,.08f),i%2==0?PlankA:PlankB);
  Box(st,pivotOffset+new Vector3(0,.5f,.05f),new Vector3(1.06f,.12f,.04f),Post);Box(st,pivotOffset+new Vector3(0,1.5f,.05f),new Vector3(1.06f,.12f,.04f),Post);Box(st,pivotOffset+new Vector3(.38f,1.0f,.07f),new Vector3(.08f,.1f,.06f),Beam);
 }
 static ArrayMesh MakeLeafMesh(){var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);AddLeaf(st,new Vector3(.55f,0,0));var m=st.Commit();m.SurfaceSetMaterial(0,Mat());return m;}
 // ---- slots ----
 public static string Canon(int t,int ix,int iz,int r,int l)
 {
  if(t==Floor||t==Stairs)return $"f:{ix}:{iz}:{l}";
  if(t==Roof)return $"3:{ix}:{iz}:{l}";
  return r switch{0=>$"w:x:{ix}:{iz}:{l}",2=>$"w:x:{ix}:{iz+1}:{l}",3=>$"w:z:{ix}:{iz}:{l}",_=>$"w:z:{ix+1}:{iz}:{l}"};
 }
 static readonly Dictionary<(int,int),float> _lvl=new();
 static float CellLevel(int ix,int iz){if(_lvl.TryGetValue((ix,iz),out var c))return c;float m=-1e9f;for(int i=0;i<=4;i++)for(int j=0;j<=4;j++)m=Math.Max(m,H(ix*Cell+i*.75f,iz*Cell+j*.75f));if(_lvl.Count>4000)_lvl.Clear();_lvl[(ix,iz)]=m;return m;}
 static float CellMin(int ix,int iz){float m=1e9f;for(int i=0;i<=2;i++)for(int j=0;j<=2;j++)m=Math.Min(m,H(ix*Cell+i*1.5f,iz*Cell+j*1.5f));return m;}
 static float StairYaw(int r)=>r switch{0=>0f,1=>-Mathf.Pi/2,2=>Mathf.Pi,_=>Mathf.Pi/2};
 /// <summary>World placement of a piece: position, yaw, and how far the ground reaches below the base.</summary>
 public static (Vector3 pos,float yaw,float low) Place(int t,int ix,int iz,int r,int l=0)
 {
  float up=l*WallH;
  if(t==Floor||t==Stairs){float b=CellLevel(ix,iz);return(new Vector3(ix*Cell+1.5f,b+up,iz*Cell+1.5f),t==Stairs?StairYaw(r):0,l>0?.45f:b-CellMin(ix,iz)+.3f);}
  if(t==Roof){float b=CellLevel(ix,iz);return(new Vector3(ix*Cell+1.5f,b+WallH+up,iz*Cell+1.5f),0,0);}
  bool alongX=r==0||r==2;float ex=r==1?ix*Cell+Cell:r==3?ix*Cell:ix*Cell+1.5f,ez=r==0?iz*Cell:r==2?iz*Cell+Cell:iz*Cell+1.5f;
  float hi=-1e9f,lo=1e9f;for(int i=0;i<=4;i++){float x=alongX?ix*Cell+i*.75f:ex,z=alongX?ez:iz*Cell+i*.75f;float h=H(x,z);hi=Math.Max(hi,h);lo=Math.Min(lo,h);}
  return(new Vector3(ex,hi+up,ez),alongX?0:Mathf.Pi/2,l>0?.3f:hi-lo+.3f);
 }
 Node3D Make(int t,int ix,int iz,int r,int l,bool ghost,Color? tint=null,Piece pc=null)
 {
  var (pos,yaw,low)=Place(t,ix,iz,r,l);var cols=new List<(Vector3,Vector3)>();var mesh=MakeMesh(t,low,cols,ghost);
  var root=new Node3D{Position=pos,Rotation=new Vector3(0,yaw,0)};
  var mi=new MeshInstance3D{Mesh=mesh,CastShadow=ghost||t==Roof?GeometryInstance3D.ShadowCastingSetting.Off:GeometryInstance3D.ShadowCastingSetting.On};
  if(ghost){var m=(StandardMaterial3D)GhostMat().Duplicate();m.AlbedoColor=tint??new Color(1,1,1,.5f);mi.MaterialOverride=m;}
  root.AddChild(mi);
  if(!ghost&&cols.Count>0)
  {
   var body=new StaticBody3D{CollisionLayer=1,CollisionMask=0};root.AddChild(body);
   foreach(var (c,s) in cols)body.AddChild(new CollisionShape3D{Position=c,Shape=new BoxShape3D{Size=s}});
  }
  if(!ghost&&t==Door&&pc!=null)
  {
   var pivot=new Node3D{Position=new Vector3(-.55f,0,0)};root.AddChild(pivot);
   pivot.AddChild(new MeshInstance3D{Mesh=_leafMesh??=MakeLeafMesh()});
   var lb=new StaticBody3D{CollisionLayer=1,CollisionMask=0};lb.AddChild(new CollisionShape3D{Position=new Vector3(.55f,1f,0),Shape=new BoxShape3D{Size=new Vector3(1.06f,2f,.12f)}});pivot.AddChild(lb);
   pc.Pivot=pivot;pc.LeafBody=lb;
  }
  return root;
 }
 static ArrayMesh _leafMesh;
 // ---- state ----
 public bool Free=>Game!=null&&Game.Creative;
 public bool CanAfford(int t)=>Free||(Game.Wood>=WoodCost[t]&&Game.Stick>=StickCost[t]);
 public string CostText(int t)=>Free?"free in Creative":$"{WoodCost[t]} wood + {StickCost[t]} sticks";
 public bool Has(string key)=>_pieces.ContainsKey(key);
 public Piece At(string key)=>_pieces.TryGetValue(key,out var p)?p:null;
 bool Supported(int ix,int iz,int l)
 {
  if(l<=0)return true;
  foreach(var p in _pieces.Values)if(p.L==l-1&&Math.Abs(p.Ix-ix)<=1&&Math.Abs(p.Iz-iz)<=1)return true;
  return false;
 }
 public string TryPlace(int t,int ix,int iz,int r,int l=0)
 {
  if(l<0||l>MaxLevel)return "Too high.";
  var key=Canon(t,ix,iz,r,l);
  if(_pieces.ContainsKey(key))return "Something is already built there.";
  if(_pieces.Count>=MaxPieces)return $"Build limit reached ({MaxPieces} pieces).";
  if(!Supported(ix,iz,l))return "Build the level below first.";
  if(!CanAfford(t))return $"Need {CostText(t)}.";
  if(!Free){Game.Wood-=WoodCost[t];Game.Stick-=StickCost[t];}
  Add(t,ix,iz,r,l,key);Game.RefreshHud();return null;
 }
 void Add(int t,int ix,int iz,int r,int l,string key)
 {
  var p=new Piece{T=t,Ix=ix,Iz=iz,R=r,L=l,Key=key};var n=Make(t,ix,iz,r,l,false,null,p);AddChild(n);p.Node=n;_pieces[key]=p;
  if(t==Stairs||(t==Floor&&l>0))_walk[(ix,iz,l)]=p;
 }
 public string TryRemove(int t,int ix,int iz,int r,int l=0)
 {
  var key=Canon(t,ix,iz,r,l);if(!_pieces.TryGetValue(key,out var p))return "Nothing to remove there.";
  _pieces.Remove(key);_walk.Remove((p.Ix,p.Iz,p.L));p.Node.QueueFree();if(!Free){Game.Wood+=WoodCost[p.T];Game.Stick+=StickCost[p.T];}Game.RefreshHud();return null;
 }
 readonly Dictionary<(int,int,int),Piece> _walk=new();
 /// <summary>Highest walkable stair or upper-floor surface at x,z that a player with feet at footY can step onto.</summary>
 public bool Surface(float x,float z,float footY,out float h)
 {
  h=0;if(_walk.Count==0)return false;bool found=false;int ix=Mathf.FloorToInt(x/Cell),iz=Mathf.FloorToInt(z/Cell);
  for(int l=0;l<=MaxLevel;l++)
  {
   if(!_walk.TryGetValue((ix,iz,l),out var p))continue;
   float b=CellLevel(ix,iz)+l*WallH,y;
   if(p.T==Stairs)
   {
    float lx=x-(ix*Cell+1.5f),lz=z-(iz*Cell+1.5f);
    float t=p.R switch{0=>(1.5f-lz)/Cell,1=>(lx+1.5f)/Cell,2=>(lz+1.5f)/Cell,_=>(1.5f-lx)/Cell};
    y=b+Mathf.Clamp(t,0,1)*(WallH+.12f);
   }
   else y=b+.12f;
   if(y<=footY+.6f&&(!found||y>h)){h=y;found=true;}
  }
  return found;
 }
 public Piece AimedDoor(Camera3D cam,float reach)
 {
  Piece best=null;float bt=reach;var o=cam.GlobalPosition;var d=-cam.GlobalBasis.Z.Normalized();
  foreach(var p in _pieces.Values)
  {
   if(p.T!=Door||p.Node==null||!p.Node.IsInsideTree())continue;
   var inv=p.Node.GlobalTransform.AffineInverse();var lo=inv*o;var ld=inv.Basis*d;
   var c=new Vector3(0,1.0f,0);var hs=new Vector3(.62f,1.05f,.3f);float t0=0,t1=1e9f;bool ok=true;
   for(int a=0;a<3;a++)
   {
    float oa=lo[a]-c[a],da=ld[a];
    if(Mathf.Abs(da)<1e-6f){if(Mathf.Abs(oa)>hs[a]){ok=false;break;}continue;}
    float ta=(-hs[a]-oa)/da,tb=(hs[a]-oa)/da;if(ta>tb)(ta,tb)=(tb,ta);t0=Math.Max(t0,ta);t1=Math.Min(t1,tb);if(t0>t1){ok=false;break;}
   }
   if(ok&&t0<bt){bt=t0;best=p;}
  }
  return best;
 }
 public void ToggleDoor(Piece p)
 {
  if(p==null||p.Pivot==null)return;p.Open=!p.Open;p.Pivot.RotationDegrees=new Vector3(0,p.Open?-100f:0f,0);p.LeafBody.CollisionLayer=p.Open?0u:1u;
 }
 public int LiveNodes{get{int n=0;foreach(var p in _pieces.Values)if(GodotObject.IsInstanceValid(p.Node))n++;return n;}}
 public List<string> Serialize()=>_pieces.Values.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>$"{p.T},{p.Ix},{p.Iz},{p.R},{p.L}").ToList();
 public void Reset(IEnumerable<string> list)
 {
  foreach(var p in _pieces.Values)p.Node.QueueFree();_pieces.Clear();_walk.Clear();
  if(list==null)return;
  foreach(var s in list.Take(MaxPieces))
  {
   var a=s.Split(',');if(a.Length!=4&&a.Length!=5)continue;int l=0;
   if(!int.TryParse(a[0],out int t)||!int.TryParse(a[1],out int ix)||!int.TryParse(a[2],out int iz)||!int.TryParse(a[3],out int r))continue;
   if(a.Length==5&&!int.TryParse(a[4],out l))continue;
   if(t<0||t>6||r<0||r>3||l<0||l>MaxLevel||Math.Abs(ix)>100000||Math.Abs(iz)>100000)continue;
   var key=Canon(t,ix,iz,r,l);if(_pieces.ContainsKey(key))continue;Add(t,ix,iz,r,l,key);
  }
 }
 // ---- aiming ----
 public void Aim(Vector3 pos,float yaw,out int ix,out int iz,out int r)
 {
  float fx=-Mathf.Sin(yaw),fz=-Mathf.Cos(yaw);float x=pos.X+fx*3.4f,z=pos.Z+fz*3.4f;
  ix=Mathf.FloorToInt(x/Cell);iz=Mathf.FloorToInt(z/Cell);float lx=x-(ix*Cell+1.5f),lz=z-(iz*Cell+1.5f);
  r=Math.Abs(lx)>Math.Abs(lz)?(lx>0?1:3):(lz>0?2:0);
 }
 // ---- UI ----
 public void BuildUi()
 {
  var ui=Game.Ui;
  BuildBtn=MkBtn("BUILD",new Color(0.42f,0.28f,0.14f,0.7f),18,45);BuildBtn.CustomMinimumSize=new Vector2(90,90);BuildBtn.SetAnchorsPreset(Control.LayoutPreset.BottomRight);BuildBtn.Position=new Vector2(-114,-124);BuildBtn.Size=new Vector2(90,90);ui.AddChild(BuildBtn);
  BuildBtn.Pressed+=()=>SetActive(!Active);
  Panel=new Panel{Name="BuildPanel",Visible=false};Panel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);Panel.Position=new Vector2(-350,-310);Panel.Size=new Vector2(700,176);
  var sb=new StyleBoxFlat{BgColor=new Color(0.05f,0.1f,0.16f,0.82f)};sb.SetCornerRadiusAll(18);Panel.AddThemeStyleboxOverride("panel",sb);ui.AddChild(Panel);
  for(int i=0;i<7;i++){int k=UiOrder[i];var b=MkBtn(Names[k],new Color("15506b"),16,14);b.Position=new Vector2(12+i*96,10);b.Size=new Vector2(92,46);Panel.AddChild(b);_sel[k]=b;b.Pressed+=()=>{Selected=k;RefreshPanel();};}
  LevelBtn=MkBtn("LEVEL 1",new Color("5a4a8a"),17,14);LevelBtn.Position=new Vector2(12,64);LevelBtn.Size=new Vector2(120,46);Panel.AddChild(LevelBtn);LevelBtn.Pressed+=()=>{Level=(Level+1)%(MaxLevel+1);RefreshPanel();};
  var place=MkBtn("PLACE",new Color("1d7a4a"),19,14);place.Position=new Vector2(144,64);place.Size=new Vector2(120,46);Panel.AddChild(place);place.Pressed+=()=>DoPlace();
  var rem=MkBtn("REMOVE",new Color("8a3a2a"),17,14);rem.Position=new Vector2(276,64);rem.Size=new Vector2(120,46);Panel.AddChild(rem);rem.Pressed+=()=>DoRemove();
  _info=new Label{Position=new Vector2(14,116),Size=new Vector2(672,56)};_info.AddThemeFontSizeOverride("font_size",15);_info.AutowrapMode=TextServer.AutowrapMode.WordSmart;Panel.AddChild(_info);
  RefreshPanel();
 }
 static Button MkBtn(string text,Color bg,int fs,float radius)
 {
  var b=new Button{Text=text};StyleBoxFlat S(Color c){var s=new StyleBoxFlat{BgColor=c};s.SetCornerRadiusAll((int)radius);return s;}
  b.AddThemeStyleboxOverride("normal",S(bg));b.AddThemeStyleboxOverride("hover",S(bg.Lightened(.15f)));b.AddThemeStyleboxOverride("pressed",S(bg.Darkened(.1f)));b.AddThemeStyleboxOverride("focus",S(bg));
  b.AddThemeFontSizeOverride("font_size",fs);b.AddThemeColorOverride("font_color",Colors.White);return b;
 }
 public void RefreshPanel()
 {
  if(_info==null)return;
  for(int i=0;i<7;i++){var c=i==Selected?new Color("2c8f5a"):new Color("15506b");var s=new StyleBoxFlat{BgColor=c};s.SetCornerRadiusAll(14);_sel[i].AddThemeStyleboxOverride("normal",s);}
  LevelBtn.Text=$"LEVEL {Level+1}";
  string hint=Selected==Stairs?"Stairs rise toward the edge you aim at.":Selected==Door?"Walk up to a door and press the action button to open or close it.":"Walls snap to the nearest edge.";
  _info.Text=$"{Names[Selected]}: {CostText(Selected)}.  You have {Game.Wood} wood, {Game.Stick} sticks.  {hint}  Level 2 and 3 need a floor or stairs below.";
 }
 public void SetActive(bool on)
 {
  Active=on&&Game.State==GameState.Game;if(Panel!=null)Panel.Visible=Active;if(!Active&&_ghost!=null){_ghost.QueueFree();_ghost=null;_ghostKey="";}
  RefreshPanel();
 }
 public string DoPlace()
 {
  if(!Active)return "off";Aim(Game.PlayerNode.Position,Game.PlayerNode.Yaw,out int ix,out int iz,out int r);
  var err=TryPlace(Selected,ix,iz,r,Level);Game.Ui.Say(err??$"{Names[Selected]} built.");RefreshPanel();return err;
 }
 public string DoRemove()
 {
  if(!Active)return "off";Aim(Game.PlayerNode.Position,Game.PlayerNode.Yaw,out int ix,out int iz,out int r);
  var err=TryRemove(Selected,ix,iz,r,Level);Game.Ui.Say(err??$"{Names[Selected]} removed, materials returned.");RefreshPanel();return err;
 }
 public override void _Process(double delta)
 {
  if(Game==null||BuildBtn==null)return;
  bool show=!CityWorld.Active&&Game.State==GameState.Game&&!Game.Ui.PauseRoot.Visible&&!Game.Ui.BackpackRoot.Visible&&!Game.Ui.SettingsRoot.Visible;
  BuildBtn.Visible=show;if(!show){if(Active)SetActive(false);return;}
  BuildBtn.Text=Active?"CLOSE":"BUILD";
  if(!Active)return;
  Aim(Game.PlayerNode.Position,Game.PlayerNode.Yaw,out int ix,out int iz,out int r);
  var key=Canon(Selected,ix,iz,r,Level);bool free=!_pieces.ContainsKey(key)&&CanAfford(Selected)&&Supported(ix,iz,Level);
  string gk=$"{Selected}|{key}|{(Selected is Wall or Doorway or Window or Door or Stairs?r:0)}|{free}";
  if(gk!=_ghostKey)
  {
   _ghost?.QueueFree();_ghostKey=gk;
   _ghost=Make(Selected,ix,iz,r,Level,true,free?new Color(.7f,1f,.7f,.55f):new Color(1f,.45f,.4f,.55f));AddChild(_ghost);
  }
  TargetKey=key;TargetR=r;TargetFree=free;
 }
}
