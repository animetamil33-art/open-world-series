using Godot;
using System.Collections.Generic;
namespace OpenWorldSeries;
/// <summary>Small stones and sticks lying on the ground. Placement is a pure hash of the tile, so it never touches terrain or tree generation.
/// Tiles stream in around the player. Picked-up items are remembered by id and saved.</summary>
public partial class PickupField:Node3D
{
 public sealed class Item{public string Id,Kind;public Vector3 Pos;public Node3D Node;}
 public const float Tile=24f,Radius=64f,TakeReach=3.2f;
 public Main Game;
 public HashSet<string> Picked=new();
 readonly Dictionary<Vector2I,List<Item>> _tiles=new();
 static Mesh _pebble,_stick;static StandardMaterial3D _stoneMat,_stickMat;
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
  return list;
 }
 Node3D Build(Item it)
 {
  Shared();
  double r=TerrainNoise.Hash2(it.Pos.X*3.1,it.Pos.Z*1.7);
  if(it.Kind=="stone")
  {
   float sc=0.3f+(float)r*0.22f;var shade=0.52f+(float)TerrainNoise.Hash2(it.Pos.X,it.Pos.Z+5)*0.2f;
   var m=new MeshInstance3D{Mesh=_pebble,Position=it.Pos+new Vector3(0,sc*0.18f,0),Scale=new Vector3(sc*(1.1f+(float)r*0.3f),sc*0.7f,sc),RotationDegrees=new Vector3(0,(float)r*360f,0),MaterialOverride=new StandardMaterial3D{AlbedoColor=new Color(shade,shade*0.98f,shade*0.93f),Roughness=0.95f}};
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
   var v=it.Pos+Vector3.Up*0.08f-o;float d=v.Length();if(d>TakeReach||d<0.05f)continue;
   float along=v.Dot(f);if(along<=0)continue;float lateral=Mathf.Sqrt(Mathf.Max(0,d*d-along*along));
   if(lateral>0.32f)continue;if(lateral<bestAng){bestAng=lateral;best=it;}
  }
  return best;
 }
 public IEnumerable<Item> Nearby(){foreach(var l in _tiles.Values)foreach(var it in l)yield return it;}
 public void Remove(Item it){Picked.Add(it.Id);it.Node?.QueueFree();it.Node=null;foreach(var l in _tiles.Values)l.Remove(it);}
}
