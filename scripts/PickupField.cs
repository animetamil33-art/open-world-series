using Godot;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Small stones and sticks lying on the ground. Placement is a pure hash of the tile, so it never touches terrain or tree generation.
/// Tiles stream in around the player. Picked-up items are remembered by id and saved.</summary>
public partial class PickupField:Node3D
{
 public sealed class Item{public string Id,Kind;public Vector3 Pos;public Node3D Node;public float Radius;public int Hits;}
 public const int BoulderHits=4;
 public const float Tile=24f,Radius=64f,TakeReach=3.2f;
 public Main Game;
 public HashSet<string> Picked=new();
 readonly Dictionary<Vector2I,List<Item>> _tiles=new();
 static Mesh _pebble,_stick;static StandardMaterial3D _stoneMat,_stickMat;
/// <summary>Smooth, lumpy rock: a displaced sphere with a flattened base, lighter top, darker underside and soft speckle. Shared per variant.</summary>
 static Mesh MakeRock(int variant,int segs,int rings,float flat)
 {
  var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
  Vector3 P(int ring,int seg,out Color col)
  {
   float v=ring/(float)rings,u=(seg%segs)/(float)segs;float phi=v*Mathf.Pi,th=u*Mathf.Tau;
   float lump=0.82f+0.34f*(float)TerrainNoise.Hash2(variant*31+(ring==0||ring==rings?0:seg%segs)*7+ring*3,variant*17+ring*11+(ring==0||ring==rings?0:seg%segs)*5);
   lump=Mathf.Lerp(lump,1f,ring==0||ring==rings?1f:0f);
   var d=new Vector3(Mathf.Sin(phi)*Mathf.Cos(th),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(th));
   var p=d*lump;p.Y=p.Y>0?p.Y*flat:p.Y*flat*0.35f;
   float top=Mathf.Clamp(d.Y*0.5f+0.5f,0,1);float spk=(float)TerrainNoise.Hash2(variant*13+seg%segs*3+ring*19,ring*7+variant);
   float g=0.33f+0.24f*top+0.05f*(spk-0.5f);col=new Color(g*1.06f,g*0.98f,g*0.86f);
   return p;
  }
  for(int r=0;r<rings;r++)for(int s=0;s<segs;s++)
  {
   var a=P(r,s,out var ca);var b=P(r,s+1,out var cb);var c=P(r+1,s,out var cc);var d=P(r+1,s+1,out var cd);
   st.SetColor(ca);st.AddVertex(a);st.SetColor(cc);st.AddVertex(c);st.SetColor(cb);st.AddVertex(b);
   st.SetColor(cb);st.AddVertex(b);st.SetColor(cc);st.AddVertex(c);st.SetColor(cd);st.AddVertex(d);
  }
  st.GenerateNormals();
  return st.Commit();
 }
 static Mesh[] _rocks;static Mesh[] _bigRocks;static StandardMaterial3D _rockMat;
 static void Rocks(){_rocks??=new[]{MakeRock(1,12,8,0.75f),MakeRock(2,12,8,0.62f),MakeRock(3,12,8,0.85f),MakeRock(4,12,8,0.7f)};_bigRocks??=new[]{MakeRock(11,16,11,1.0f),MakeRock(12,16,11,0.9f),MakeRock(13,16,11,1.05f)};_rockMat??=new StandardMaterial3D{AlbedoColor=Colors.White,VertexColorUseAsAlbedo=true,Roughness=0.9f};}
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
    float h=TerrainNoise.HeightAtFar(x,z);if(h<0.5f)continue;
    list.Add(new Item{Id=$"{i}:{j}:{kind}:{s}",Kind=kind==0?"stone":"stick",Pos=new Vector3(x,h,z)});
   }
  }
  if(TerrainNoise.Hash2(i*17+3,j*19+7)<0.5)
  {
   float x=(i+0.15f+0.7f*(float)TerrainNoise.Hash2(i*41+5,j*43+9))*Tile,z=(j+0.15f+0.7f*(float)TerrainNoise.Hash2(i*47+13,j*53+19))*Tile;
   float h=TerrainNoise.HeightAtFar(x,z);
   if(h>=0.5f)list.Add(new Item{Id=$"{i}:{j}:2:0",Kind="boulder",Pos=new Vector3(x,h,z),Radius=0.55f+0.35f*(float)TerrainNoise.Hash2(i*59+1,j*61+2)});
  }
  return list;
 }
 Node3D BuildBoulder(Item it)
 {
  Rocks();float R=it.Radius;double r=TerrainNoise.Hash2(it.Pos.X*2.3,it.Pos.Z*1.3);var mat=_rockMat;
  var body=new StaticBody3D{Position=it.Pos+new Vector3(0,R*0.55f,0),CollisionLayer=1,CollisionMask=0};
  body.AddChild(new CollisionShape3D{Shape=new SphereShape3D{Radius=R*0.95f}});
  var core=new MeshInstance3D{Mesh=_bigRocks[(int)(r*3)%3],Scale=new Vector3(R*1.1f,R*0.95f,R),RotationDegrees=new Vector3(0,(float)r*360f,0),MaterialOverride=mat};body.AddChild(core);
  var lump=new MeshInstance3D{Mesh=_bigRocks[(int)(r*7)%3],Position=new Vector3(R*0.55f,-R*0.15f,R*0.35f),Scale=new Vector3(R*0.55f,R*0.45f,R*0.5f),MaterialOverride=mat};body.AddChild(lump);
  var lump2=new MeshInstance3D{Mesh=_bigRocks[(int)(r*11)%3],Position=new Vector3(-R*0.5f,R*0.2f,-R*0.4f),Scale=new Vector3(R*0.5f,R*0.4f,R*0.45f),MaterialOverride=mat};body.AddChild(lump2);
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
 Node3D Build(Item it)
 {
  Shared();
  if(it.Kind=="boulder")return BuildBoulder(it);
  double r=TerrainNoise.Hash2(it.Pos.X*3.1,it.Pos.Z*1.7);
  if(it.Kind=="stone")
  {
   Rocks();float sc=0.13f+(float)r*0.1f;int vi=(int)(TerrainNoise.Hash2(it.Pos.X+4,it.Pos.Z+9)*4)%4;
   var m=new MeshInstance3D{Mesh=_rocks[vi],Position=it.Pos+new Vector3(0,sc*0.2f,0),Scale=new Vector3(sc*(1.0f+(float)r*0.5f),sc,sc*(0.85f+(float)r*0.3f)),RotationDegrees=new Vector3((float)r*8f-4f,(float)r*360f,(float)r*8f-4f),MaterialOverride=_rockMat};
   return m;
  }
  var st=new MeshInstance3D{Mesh=_stick,Position=it.Pos+new Vector3(0,0.035f,0),RotationDegrees=new Vector3(0,(float)r*360f,90f),Scale=new Vector3(1,0.75f+(float)r*0.6f,1),MaterialOverride=_stickMat};
  var twig=new MeshInstance3D{Mesh=_stick,Position=new Vector3(0.05f,0.05f,0),RotationDegrees=new Vector3(0,0,-38f),Scale=new Vector3(0.7f,0.4f,0.7f),MaterialOverride=_stickMat};st.AddChild(twig);
  return st;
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
  int ci=Mathf.FloorToInt(p.X/Tile),cj=Mathf.FloorToInt(p.Z/Tile),span=Mathf.CeilToInt(Radius/Tile);
  for(int j=cj-span;j<=cj+span;j++)for(int i=ci-span;i<=ci+span;i++)
  {
   var key=new Vector2I(i,j);if(_tiles.ContainsKey(key))continue;
   var list=Generate(i,j);list.RemoveAll(x=>Picked.Contains(x.Id));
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
