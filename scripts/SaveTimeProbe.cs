using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class SaveTimeProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSSAVE {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);Game.CurrentWorld.clockRunning=false;
  string path="user://probe_time_save.json";
  // old-format save: no gameMinutes key
  string old="{\"v\":1,\"t\":1,\"x\":3,\"z\":4,\"flying\":false,\"yaw\":0,\"pitch\":0,\"wood\":6,\"won\":false,\"packedCampfires\":0,\"hotbarItems\":[\"wood\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"],\"inventoryItems\":[\"wood\"],\"selectedSlot\":0,\"chopped\":[],\"choppedAt\":{},\"hurt\":{}}";
  { using var f=FileAccess.Open(path,FileAccess.ModeFlags.Write);f.StoreString(old); }
  var before=FileAccess.GetFileAsBytes(path);
  var d=WorldSaveManager.Load(path);
  Check(d!=null&&d.wood==6&&!d.gameMinutes.HasValue,"old save loads, wood kept, no time field");
  Check(before.SequenceEqual(FileAccess.GetFileAsBytes(path)),"loading does not modify old save bytes");
  // new save round trip
  var n=new WorldSaveManager.SaveData{wood=2,x=1,z=1,gameMinutes=1234,hotbarItems=new string[9],inventoryItems=new string[33]};
  WorldSaveManager.Save(n,path);
  var r=WorldSaveManager.Load(path);
  Check(r!=null&&r.gameMinutes==1234&&r.wood==2,"time of day round-trips through save");
  GD.Print($"OWSSAVEDONE pass={pass} fail={fail}");DirAccess.RemoveAbsolute(path);GetTree().Quit(fail==0?0:1);
 }
}
