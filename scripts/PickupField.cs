using Godot;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Small stones and sticks lying on the ground. Placement is a pure hash of the tile, so it never touches terrain or tree generation.
/// Tiles stream in around the player. Picked-up items are remembered by id and saved.</summary>
public partial class PickupField:Node3D
{
 public sealed class Item{public string Id,Kind;public Vector3 Pos;public Vector3 LPos;public Node3D Node;public float Radius;public int Hits;}
 public const int BoulderHits=4;
 public const float Tile=24f,Radius=64f,TakeReach=3.2f;
 // Generator 7: tiles are indexed in LOGICAL world coordinates so a tile's ids and contents never
 // change when the world origin shifts. Positions are converted back to local for the scene.
 static Vector3 OriginOffset=>new((float)WorldOrigin.X,0f,(float)WorldOrigin.Z);
 /// <summary>Ground height at a LOGICAL point. HeightAtFar already adds the origin, so pass the local point.</summary>
 static float GroundAtLogical(float lx,float lz)=>WorldSeedManager.GeneratorVersion>=10
   ? Gen10Terrain.HeightD(lx,lz)
   : TerrainNoise.HeightAtFar(lx-(float)WorldOrigin.X,lz-(float)WorldOrigin.Z);
 /// <summary>Generator 10 digs river channels, so a stone or stick must not be placed in the water
 /// (and must sit on the carved bed, not the old ground height above it).</summary>
 static bool InWater(float lx,float lz)=>WorldSeedManager.GeneratorVersion>=10&&Gen10Terrain.WetD(lx,lz);
 public Main Game;
 public HashSet<string> Picked=new();
 readonly Dictionary<Vector2I,List<Item>> _tiles=new();
 static Mesh _pebble,_stick;static StandardMaterial3D _stoneMat,_stickMat;
public static readonly string[] RockTypes={"granite","sandstone","mossy","slate","rust","crystal"};
 static readonly Color[][] Pal={
  new[]{new Color("a9b2bd"),new Color("858e9b"),new Color("5f6773"),new Color("c7cdd5")},
  new[]{new Color("e0b878"),new Color("c79658"),new Color("9a6f3f"),new Color("b9854a")},
  new[]{new Color("8d8f86"),new Color("6e7069"),new Color("4d4f4a"),new Color("a3a59b")},
  new[]{new Color("7d7a9c"),new Color("5d5a7c"),new Color("3e3c58"),new Color("9a97bb")},
  new[]{new Color("c98763"),new Color("a8603f"),new Color("7a4229"),new Color("3f2a22")},
  new[]{new Color("e8d8ff"),new Color("c2a8ea"),new Color("8f78c4"),new Color("f7ecff")}};
 static Color Tint(Color c,double h,float amt){float k=1f+(float)(h-0.5)*amt;return new Color(Mathf.Clamp(c.R*k,0,1),Mathf.Clamp(c.G*k,0,1),Mathf.Clamp(c.B*k,0,1));}
 static void Tri(SurfaceTool st,Vector3 a,Vector3 b,Vector3 c,Color col)
 {
  var n=-(b-a).Cross(c-a);if(n.LengthSquared()<1e-10f)return;n=n.Normalized();
  st.SetColor(col);st.SetNormal(n);st.AddVertex(a);st.SetColor(col);st.SetNormal(n);st.AddVertex(b);st.SetColor(col);st.SetNormal(n);st.AddVertex(c);
 }
 /// <summary>Flat-shaded anime rock: a jittered, shaped sphere whose faces take 3 toned colors (top light, side mid, underside dark), plus per-type detail: speckles, sandstone strata, moss caps, rust flecks. Shared per type and variant.</summary>
 static Mesh MakeRock(int type,int variant,int segs,int rings)
 {
  var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);var pal=Pal[type];
  // One shape family per type. Variants only differ by a few percent of surface wobble.
  float amp=type switch{0=>.07f,1=>.05f,2=>.08f,3=>.06f,_=>.07f}*(variant%2==0?1f:1.3f);
  float expo=type==1?.62f:1f;
  Vector3 S=type switch{0=>new Vector3(1f,.78f,.9f),1=>new Vector3(1f,.72f,1f),2=>new Vector3(1f,1.05f,1f),3=>new Vector3(1.4f,.38f,1.05f),_=>new Vector3(.66f,1.3f,.7f)};
  float bottom=type switch{0=>.55f,1=>.25f,2=>.12f,3=>.6f,_=>.45f};
  Vector3 Dir(int ring,int seg){int sg=seg%segs;float v=ring/(float)rings,u=sg/(float)segs;float phi=v*Mathf.Pi,th=u*Mathf.Tau;var d=new Vector3(Mathf.Sin(phi)*Mathf.Cos(th),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(th));
   if(expo!=1f)d=new Vector3(Mathf.Sign(d.X)*Mathf.Pow(Mathf.Abs(d.X),expo),Mathf.Sign(d.Y)*Mathf.Pow(Mathf.Abs(d.Y),expo),Mathf.Sign(d.Z)*Mathf.Pow(Mathf.Abs(d.Z),expo))*.88f;return d;}
  Vector3 P(int ring,int seg)
  {
   int sg=seg%segs;bool pole=ring==0||ring==rings;
   float lump=pole?1f:1f-amp*.5f+amp*(float)TerrainNoise.Hash2(variant*31+type*101+sg*7+ring*3,variant*17+type*13+ring*11+sg*5);
   var p=Dir(ring,seg)*lump;p.Y=p.Y>0?p.Y:p.Y*bottom;return p*S;
  }
  Vector3 N(int ring,int seg){var d=Dir(ring,seg);var q=new Vector3(d.X/(S.X*S.X),(d.Y>0?d.Y/(S.Y*S.Y):d.Y/(S.Y*S.Y*bottom*bottom)),d.Z/(S.Z*S.Z));return q.Normalized();}
  int tid=0;
  for(int r=0;r<rings;r++)for(int s=0;s<segs;s++)
  {
   var a=P(r,s);var b=P(r,s+1);var c=P(r+1,s);var d=P(r+1,s+1);
   var na=N(r,s);var nb=N(r,s+1);var nc=N(r+1,s);var nd=N(r+1,s+1);
   for(int t=0;t<2;t++)
   {
    var (x,y,z)=t==0?(a,c,b):(b,c,d);var (nx,ny,nz)=t==0?(na,nc,nb):(nb,nc,nd);
    var fn=-(y-x).Cross(z-x);if(fn.LengthSquared()<1e-10f){tid++;continue;}fn=fn.Normalized();
    var cen=(x+y+z)/3f;double h=TerrainNoise.Hash2(variant*53+type*7+tid*3,tid*5+variant+type*29);double h2=TerrainNoise.Hash2(tid*11+variant*3,type*3+tid);
    float up=(nx.Y+ny.Y+nz.Y)/3f;Color col=up>0.5f?pal[0]:up>-0.15f?pal[1]:pal[2];col=Tint(col,h,0.1f);
    if(type==1){int band=(int)Mathf.Floor((cen.Y/S.Y+1f)*3.2f);if(band%2==0&&up<0.6f)col=Tint(pal[3],h,0.08f);}
    if(type==2&&(up>0.55f||(up>0.2f&&h2>0.5)))col=Tint(up>0.8f?new Color("74b043"):new Color("578f35"),h,0.15f);
    if(type==4&&h2>0.965)col=pal[3];
    if(type==0&&h2>0.93)col=pal[3];
    if(type==3&&h2>0.92)col=pal[3];
    st.SetColor(col);st.SetNormal(nx);st.AddVertex(x);st.SetColor(col);st.SetNormal(ny);st.AddVertex(y);st.SetColor(col);st.SetNormal(nz);st.AddVertex(z);
    tid++;
   }
  }
  return st.Commit();
 }
 /// <summary>Crystal cluster: a few leaning hexagonal prisms with pointed tips on a small rock base.</summary>
 static Mesh MakeCrystal(int variant)
 {
  var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);var pal=Pal[5];
  void Prism(Vector3 baseP,Vector3 dir,float len,float rad,int seed)
  {
   dir=dir.Normalized();var side=dir.Cross(Vector3.Forward);if(side.LengthSquared()<.01f)side=dir.Cross(Vector3.Right);side=side.Normalized();var up2=dir.Cross(side).Normalized();
   var ring0=new Vector3[6];var ring1=new Vector3[6];
   for(int i=0;i<6;i++){float an=i*Mathf.Tau/6f;var o=(side*Mathf.Cos(an)+up2*Mathf.Sin(an))*rad;ring0[i]=baseP+o;ring1[i]=baseP+dir*len*.78f+o*.92f;}
   var tip=baseP+dir*len;
   for(int i=0;i<6;i++)
   {
    int j=(i+1)%6;double h=TerrainNoise.Hash2(seed*7+i,variant*3+seed);
    var n=(ring1[i]-ring0[i]).Cross(ring0[j]-ring0[i]);float lit=Mathf.Clamp(n.Normalized().Dot(new Vector3(.3f,.9f,.4f))*0.5f+0.5f,0,1);
    var cs=lit>0.66f?pal[0]:lit>0.4f?pal[1]:pal[2];cs=Tint(cs,h,0.12f);
    Tri(st,ring0[i],ring0[j],ring1[i],cs);Tri(st,ring0[j],ring1[j],ring1[i],cs);
    var ct=Tint(h>0.5?pal[3]:pal[0],h,0.1f);Tri(st,ring1[i],ring1[j],tip,ct);
   }
  }
  int n=4+variant%2;
  for(int i=0;i<n;i++)
  {
   float an=i*Mathf.Tau/n+variant;float lean=0.25f+0.35f*(float)TerrainNoise.Hash2(i*5+variant,9);
   Prism(new Vector3(Mathf.Cos(an)*0.28f,-0.05f,Mathf.Sin(an)*0.28f),new Vector3(Mathf.Cos(an)*lean,1f,Mathf.Sin(an)*lean),0.9f+0.7f*(float)TerrainNoise.Hash2(i*3+variant,4),0.13f+0.07f*(float)TerrainNoise.Hash2(i+variant,8),i);
  }
  Prism(new Vector3(0,-0.05f,0),Vector3.Up,1.75f,0.17f,9);
  return st.Commit();
 }
 static Mesh[][] _small,_big;static Mesh[] _crystals;static StandardMaterial3D _rockMat;
 public static int RockVerts(Mesh m)=>(m as ArrayMesh)?.SurfaceGetArrayLen(0)??0;
 public static int VertexTotal()
 {Rocks();int t=0;foreach(var a in _small)foreach(var m in a)t+=RockVerts(m);foreach(var a in _big)foreach(var m in a)t+=RockVerts(m);foreach(var m in _crystals)t+=RockVerts(m);return t;}
 public static Mesh SmallMesh(int type,int v){Rocks();return type==5?_crystals[v%2]:_small[type][v%2];}
 public static Mesh BigMesh(int type,int v){Rocks();return type==5?_crystals[v%2]:_big[type][v%2];}
 static void Rocks()
 {
  if(_small==null){_small=new Mesh[5][];_big=new Mesh[5][];for(int t=0;t<5;t++){_small[t]=new[]{MakeRock(t,1,12,8),MakeRock(t,2,12,8)};_big[t]=new[]{MakeRock(t,11,16,10),MakeRock(t,12,16,10)};}_crystals=new[]{MakeCrystal(0),MakeCrystal(1)};}
  _rockMat??=new StandardMaterial3D{AlbedoColor=Colors.White,VertexColorUseAsAlbedo=true,Roughness=1f,MetallicSpecular=0f,Metallic=0f};
 }
 /// <summary>Rock type by hash of position: granite 25%, sandstone 20%, mossy 20%, slate 15%, rust 10%, crystal 10%.</summary>
 public static int ForceType=-1;
 public static int TypeFor(Vector3 pos)
 {
  if(ForceType>=0)return ForceType;
  double h=TerrainNoise.Hash2(pos.X*0.37+5,pos.Z*0.53+2);
  return h<0.25?0:h<0.45?1:h<0.65?2:h<0.8?3:h<0.9?4:5;
 }
 static void Shared()
 {
  _pebble??=new SphereMesh{Radius=0.5f,Height=0.62f,RadialSegments=10,Rings=5};
  _stick??=new CylinderMesh{TopRadius=0.022f,BottomRadius=0.03f,Height=0.7f,RadialSegments=6,Rings=1};
  _stoneMat??=new StandardMaterial3D{AlbedoColor=Colors.White,VertexColorUseAsAlbedo=false,Roughness=0.95f};
  _stickMat??=new StandardMaterial3D{AlbedoColor=new Color("6e4b2c"),Roughness=0.95f};
 }
 public static List<Item> Generate(int i,int j)
 {
  var list=new List<Item>();
  for(int kind=0;kind<2;kind++)
  {
   int n=1+(int)(TerrainNoise.Hash2(i*3+kind,j*5+91)*3);
   for(int s=0;s<n;s++)
   {
    float x=(i+(float)TerrainNoise.Hash2(i*131+s*7+kind*53,j*173+11))*Tile,z=(j+(float)TerrainNoise.Hash2(i*97+s*13+kind*29,j*211+17))*Tile;
    if(InWater(x,z))continue;
    float h=GroundAtLogical(x,z);if(h<0.5f)continue;
    list.Add(new Item{Id=$"{i}:{j}:{kind}:{s}",Kind=kind==0?"stone":"stick",Pos=new Vector3(x,h,z),LPos=new Vector3(x,h,z)});
   }
  }
  if(TerrainNoise.Hash2(i*17+3,j*19+7)<0.5)
  {
   float x=(i+0.15f+0.7f*(float)TerrainNoise.Hash2(i*41+5,j*43+9))*Tile,z=(j+0.15f+0.7f*(float)TerrainNoise.Hash2(i*47+13,j*53+19))*Tile;
   if(InWater(x,z))return list;
   float h=GroundAtLogical(x,z);
   if(h>=0.5f)list.Add(new Item{Id=$"{i}:{j}:2:0",Kind="boulder",Pos=new Vector3(x,h,z),LPos=new Vector3(x,h,z),Radius=0.55f+0.35f*(float)TerrainNoise.Hash2(i*59+1,j*61+2)});
  }
  return list;
 }
 Node3D BuildBoulder(Item it)
 {
  Rocks();float R=it.Radius;double r=TerrainNoise.Hash2(it.LPos.X*2.3,it.LPos.Z*1.3);var mat=_rockMat;int type=TypeFor(it.LPos);int v=(int)(r*10)%2;
  var body=new StaticBody3D{Position=it.Pos+new Vector3(0,R*0.55f,0),CollisionLayer=1,CollisionMask=0};
  body.AddChild(new CollisionShape3D{Shape=new SphereShape3D{Radius=R*0.95f}});
  int bt=type==5?3:type;
  var core=new MeshInstance3D{Position=new Vector3(0,-R*0.26f,0),Mesh=_big[bt][v],Scale=new Vector3(R*1.1f,R*0.95f,R),RotationDegrees=new Vector3(0,(float)r*360f,0),MaterialOverride=mat};body.AddChild(core);
  var lump=new MeshInstance3D{Mesh=_big[bt][1-v],Position=new Vector3(R*0.55f,-R*0.38f,R*0.35f),Scale=new Vector3(R*0.55f,R*0.45f,R*0.5f),RotationDegrees=new Vector3(0,(float)r*200f,0),MaterialOverride=mat};body.AddChild(lump);
  var lump2=new MeshInstance3D{Mesh=_big[bt][v],Position=new Vector3(-R*0.5f,-R*0.12f,-R*0.4f),Scale=new Vector3(R*0.5f,R*0.4f,R*0.45f),RotationDegrees=new Vector3(0,(float)r*90f,0),MaterialOverride=mat};body.AddChild(lump2);
  if(type==5){var cr=new MeshInstance3D{Mesh=_crystals[v],Position=new Vector3(R*0.1f,R*0.3f,0),Scale=Vector3.One*R*0.75f,RotationDegrees=new Vector3(0,(float)r*360f,0),MaterialOverride=mat};body.AddChild(cr);}
  return body;
 }
 public Item AimedBoulder(Camera3D cam,float reach)
 {
  var o=cam.GlobalPosition;var f=-cam.GlobalBasis.Z.Normalized();Item best=null;float bd=1e9f;
  foreach(var l in _tiles.Values)foreach(var it in l)
  {
   if(it.Kind!="boulder")continue;var c=it.Pos+Vector3.Up*it.Radius*0.55f;var v=c-o;float along=v.Dot(f);if(along<=0)continue;
   float lateral=Mathf.Sqrt(Mathf.Max(0,v.LengthSquared()-along*along));if(lateral>it.Radius*0.9f)continue;float d=Mathf.Max(0,along-it.Radius);if(d>reach)continue;
   if(d<bd){bd=d;best=it;}
  }
  return best;
 }
 public Node3D BuildPreview(Item it)=>Build(it);
 Node3D Build(Item it)
 {
  Shared();
  if(it.Kind=="boulder")return BuildBoulder(it);
  double r=TerrainNoise.Hash2(it.LPos.X*3.1,it.LPos.Z*1.7);
  if(it.Kind=="stone")
  {
   Rocks();int type=TypeFor(it.LPos);float sc=(type==5?0.1f:0.13f)+(float)r*0.1f;int vi=(int)(TerrainNoise.Hash2(it.LPos.X+4,it.LPos.Z+9)*4)%2;
   var m=new MeshInstance3D{Mesh=type==5?_crystals[vi]:_small[type][vi],Position=it.Pos+new Vector3(0,sc*0.2f,0),Scale=new Vector3(sc*(1.0f+(float)r*0.5f),sc,sc*(0.85f+(float)r*0.3f)),RotationDegrees=new Vector3((float)r*8f-4f,(float)r*360f,(float)r*8f-4f),MaterialOverride=_rockMat};
   return m;
  }
  var st=new MeshInstance3D{Mesh=_stick,Position=it.Pos+new Vector3(0,0.035f,0),RotationDegrees=new Vector3(0,(float)r*360f,90f),Scale=new Vector3(1,0.75f+(float)r*0.6f,1),MaterialOverride=_stickMat};
  var twig=new MeshInstance3D{Mesh=_stick,Position=new Vector3(0.05f,0.05f,0),RotationDegrees=new Vector3(0,0,-38f),Scale=new Vector3(0.7f,0.4f,0.7f),MaterialOverride=_stickMat};st.AddChild(twig);
  return st;
 }
 /// <summary>Origin moved: local positions changed, but the logical tiles (and the picked ids) did not. Drop the scene copies and let Tick rebuild them.</summary>
 public void Rebase()
 {
  foreach(var l in _tiles.Values)foreach(var it in l)it.Node?.QueueFree();
  _tiles.Clear();_acc=1;
 }
 public void Reset(IEnumerable<string> picked)
 {
  foreach(var l in _tiles.Values)foreach(var it in l)it.Node?.QueueFree();
  _tiles.Clear();Picked=new HashSet<string>(picked??new string[0]);
 }
 double _acc;
 public void Tick(Vector3 p,double dt)
 {
  _acc+=dt;if(_acc<0.4&&_tiles.Count>0)return;_acc=0;
  int ci=Mathf.FloorToInt((p.X+(float)WorldOrigin.X)/Tile),cj=Mathf.FloorToInt((p.Z+(float)WorldOrigin.Z)/Tile),span=Mathf.CeilToInt(Radius/Tile);
  var off=OriginOffset;
  for(int j=cj-span;j<=cj+span;j++)for(int i=ci-span;i<=ci+span;i++)
  {
   var key=new Vector2I(i,j);if(_tiles.ContainsKey(key))continue;
   var list=Generate(i,j);foreach(var it in list){it.LPos=it.Pos;it.Pos-=off;}list.RemoveAll(x=>Picked.Contains(x.Id));
   foreach(var it in list){it.Node=Build(it);AddChild(it.Node);}
   _tiles[key]=list;
  }
  var drop=new List<Vector2I>();foreach(var k in _tiles.Keys)if(Mathf.Abs(k.X-ci)>span+1||Mathf.Abs(k.Y-cj)>span+1)drop.Add(k);
  foreach(var k in drop){foreach(var it in _tiles[k])it.Node?.QueueFree();_tiles.Remove(k);}
 }
 /// <summary>The pickup the crosshair is on, within hand reach.</summary>
 public Item Aimed(Camera3D cam)
 {
  var o=cam.GlobalPosition;var f=-cam.GlobalBasis.Z.Normalized();Item best=null;float bestAng=1e9f;
  foreach(var l in _tiles.Values)foreach(var it in l)
  {
   if(it.Kind=="boulder")continue;var v=it.Pos+Vector3.Up*0.08f-o;float d=v.Length();if(d>TakeReach||d<0.05f)continue;
   float along=v.Dot(f);if(along<=0)continue;float lateral=Mathf.Sqrt(Mathf.Max(0,d*d-along*along));
   if(lateral>0.32f)continue;if(lateral<bestAng){bestAng=lateral;best=it;}
  }
  return best;
 }
 public IEnumerable<Item> Nearby(){foreach(var l in _tiles.Values)foreach(var it in l)yield return it;}
 public void Remove(Item it){Picked.Add(it.Id);it.Node?.QueueFree();it.Node=null;foreach(var l in _tiles.Values)l.Remove(it);}
}
