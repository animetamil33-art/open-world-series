using Godot;
using System;
using System.Linq;
namespace OpenWorldSeries;
public partial class PickupProbe:Node
{
 public Main Game;int pass,fail;
 void Check(bool ok,string n){GD.Print($"OWSPICK {(ok?"PASS":"FAIL")} {n}");if(ok)pass++;else fail++;}
 async System.Threading.Tasks.Task Frames(int n=4){for(int i=0;i<n;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
 async System.Threading.Tasks.Task Draw(){for(int i=0;i<4;i++)await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);}
 void Shot(string name){using var im=GetViewport().GetTexture().GetImage();im.SavePng("/downloads/"+name+".png");}
 void Look(Vector3 target,float dist=1.5f,float eye=1.55f){var p=Game.PlayerNode;p.Position=target+new Vector3(0,eye,dist);p.Cam.LookAt(target+new Vector3(0,0.1f,0));}
 public override async void _Ready()
 {
  await Frames(12);Game.SetState(GameState.Game);var pl=Game.PlayerNode;pl.SetProcess(false);Game.World.Vegetation.SwayEnabled=false;
  string sp=Game.CurrentSavePath;byte[] orig=sp!=null&&FileAccess.FileExists(sp)?FileAccess.GetFileAsBytes(sp):null;
  string mode=Game.CurrentWorld.mode,diff=Game.CurrentWorld.difficulty;Game.CurrentWorld.mode="survival";Game.CurrentWorld.difficulty="normal";
  Game.Stone=0;Game.Stick=0;Game.Wood=0;Game.HasAxe=false;Game.HotbarItems=new[]{"","","","","","","","",""};Game.InventoryItems=new string[33];Game.Health=WorldRules.MaxHealth;
  // deterministic generation
  var a=PickupField.Generate(4,-7);var b=PickupField.Generate(4,-7);
  Check(a.Count>0&&a.Count==b.Count&&a.Zip(b).All(t=>t.First.Id==t.Second.Id&&t.First.Pos==t.Second.Pos),"pickup placement is deterministic per tile");
  pl.Position=new Vector3(0,TerrainNoise.HeightAtFar(0,0)+1.65f,0);Game.Pickups.Reset(null);Game.Pickups.Tick(pl.Position,5);await Frames(4);
  var all=Game.Pickups.Nearby().ToList();int stones=all.Count(i=>i.Kind=="stone"),sticks=all.Count(i=>i.Kind=="stick");
  GD.Print($"OWSPICK info stones={stones} sticks={sticks}");
  Check(stones>10&&sticks>10,"stones and sticks are scattered around the player");
  var stone=all.Where(i=>i.Kind=="stone").OrderBy(i=>i.Pos.DistanceSquaredTo(pl.Position)).First();
  Look(stone.Pos);await Frames(6);await Draw();Shot("b57-stone-aim");
  Check(Game.Pickups.Aimed(pl.Cam)==stone,"crosshair on a small stone aims it");
  await Frames(3);Check(Game.Ui.ChopBtn.Text=="TAKE"&&Game.Ui.Reticle.Target,"button reads TAKE and reticle turns green");
  var sw=Game.Ui.ChopBtn.Text;
  Game.Chop();Check(Game.Stone==1&&stone.Node==null&&Game.Pickups.Picked.Contains(stone.Id),"hand pickup gives 1 stone and removes it");
  Check(Game.Health==WorldRules.MaxHealth,"picking up costs no health");
  var stick=Game.Pickups.Nearby().Where(i=>i.Kind=="stick").OrderBy(i=>i.Pos.DistanceSquaredTo(pl.Position)).First();
  Look(stick.Pos);await Frames(6);await Draw();Shot("b57-stick-aim");
  Check(Game.Pickups.Aimed(pl.Cam)==stick,"crosshair on a stick aims it");
  Game.Chop();Check(Game.Stick==1,"hand pickup gives 1 stick");
  Look(stone.Pos+new Vector3(30,0,30));await Frames(4);Check(Game.Pickups.Aimed(pl.Cam)==null,"far from any pickup nothing is aimed");
  // saves
  Game.Stone=3;Check(Game.SaveGame(),"save with stones");var d=WorldSaveManager.Load(Game.CurrentSavePath);
  Check(d.stone==3&&d.stick==1&&d.picked!=null&&d.picked.Contains(stone.Id),"stone, sticks and picked ids round-trip in save");
  Game.Stone=0;Game.Stick=0;Game.Pickups.Reset(null);Game.ApplySave(d,true);pl.Position=new Vector3(0,TerrainNoise.HeightAtFar(0,0)+1.65f,0);Game.Pickups.Tick(pl.Position,5);
  Check(Game.Stone==3&&Game.Stick==1&&!Game.Pickups.Nearby().Any(i=>i.Id==stone.Id),"load restores counts and picked stones stay gone");
  string path="user://probe_pick_old.json";
  { using var f=FileAccess.Open(path,FileAccess.ModeFlags.Write);f.StoreString("{\"v\":1,\"t\":1,\"x\":3,\"z\":4,\"flying\":false,\"yaw\":0,\"pitch\":0,\"wood\":6,\"won\":false,\"packedCampfires\":0,\"hotbarItems\":[\"wood\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\"],\"inventoryItems\":[\"wood\"],\"selectedSlot\":0}"); }
  var before=FileAccess.GetFileAsBytes(path);var o=WorldSaveManager.Load(path);
  Check(o!=null&&before.SequenceEqual(FileAccess.GetFileAsBytes(path)),"old save loads, bytes unchanged");
  Game.ApplySave(o,true);Check(Game.Wood==6&&Game.Stone==0&&Game.Stick==0&&Game.Health==WorldRules.MaxHealth&&Game.Pickups.Picked.Count==0,"old save: wood kept, no stone or sticks, full health");
  // rules
  var rng=new Random(5);int hmin=99,hmax=0,amin=99,amax=0;long hs=0,as_=0;for(int i=0;i<4000;i++){int h=WorldRules.HandWood(rng),x=WorldRules.AxeWood(rng);hmin=Math.Min(hmin,h);hmax=Math.Max(hmax,h);amin=Math.Min(amin,x);amax=Math.Max(amax,x);hs+=h;as_+=x;}
  Check(hmin==1&&hmax==3&&amin==6&&amax==9&&hs!=hmin*4000&&hmax!=hmin,"wood per hit is random: hand 1-3, axe 6-9");
  int handHits=ResourceGenerator.MaxHp/WorldRules.ChopDamage(Game.CurrentWorld),axeHits=(int)Math.Ceiling(ResourceGenerator.MaxHp/(double)(WorldRules.ChopDamage(Game.CurrentWorld)+WorldRules.AxeBonus));
  GD.Print($"OWSPICK info handHits={handHits} axeHits={axeHits} avgHandPerTree={hs/4000.0*handHits:0.0} avgAxePerTree={as_/4000.0*axeHits:0.0}");
  Check(axeHits<handHits&&as_/4000.0*axeHits>hs/4000.0*handHits,"axe fells faster and yields more wood per tree on average");
  // hurt floor and axe is free
  var tree=Game.World.Vegetation.Trees.OrderBy(t=>t.Position.DistanceSquaredTo(new Vector3(6,0,6))).First();
  tree.Basis=Basis.Identity;tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;Look(tree.GlobalPosition+Vector3.Up*1.1f,2.0f,1.65f);Game.Pickups.Reset(Game.Pickups.Picked);await Frames(35);
  Game.Wood=0;Game.Health=WorldRules.HurtFloor;Game.Chop();Check(tree.Hp==ResourceGenerator.MaxHp&&Game.Wood==0&&Game.Health==WorldRules.HurtFloor,"too hurt: bare hands refused");
  Game.Health=50;Game.Chop();Check(tree.Hp==ResourceGenerator.MaxHp-1&&Game.Wood>=1&&Game.Wood<=3&&Game.Health==50-WorldRules.HandHurt,"bare-hand hit: 1 damage, 1-3 wood, costs 3 health");
  Game.HasAxe=true;Game.HotbarItems[0]="axe";Game.SelectedSlot=0;Game.RefreshHud();int w=Game.Wood;float hh=Game.Health;tree.Hp=ResourceGenerator.MaxHp;await Frames(35);Game.Chop();
  Check(tree.Hp==ResourceGenerator.MaxHp-3&&Game.Wood>=w+6&&Game.Wood<=w+9&&Game.Health>=hh,"axe hit: 3 damage, 6-9 wood, no health cost");
  Game.Health=WorldRules.HurtFloor;tree.Hp=ResourceGenerator.MaxHp;await Frames(35);Game.Chop();Check(tree.Hp<ResourceGenerator.MaxHp,"axe still works when too hurt for fists");
  // creative
  Game.CurrentWorld.mode="creative";tree.Hp=ResourceGenerator.MaxHp;tree.Visible=true;Game.Health=WorldRules.MaxHealth;Game.HasAxe=false;Game.RefreshHud();await Frames(35);Game.Chop();Check(tree.Hp<=0&&Game.Health==WorldRules.MaxHealth,"creative: instant harvest, no health cost");
  Game.CurrentWorld.mode="survival";
  // big stones and pickaxe
  Game.Pickups.Reset(null);pl.Position=new Vector3(0,TerrainNoise.HeightAtFar(0,0)+1.65f,0);Game.Pickups.Tick(pl.Position,5);await Frames(4);
  var boulders=Game.Pickups.Nearby().Where(i=>i.Kind=="boulder").OrderBy(i=>i.Pos.DistanceSquaredTo(pl.Position)).ToList();
  GD.Print($"OWSPICK info boulders={boulders.Count}");Check(boulders.Count>=4,"big stones are scattered around the player");
  var rock=boulders[0];var rc=rock.Pos+Vector3.Up*rock.Radius*0.55f;
  Game.Stone=0;Game.Wood=0;Game.HasPickaxe=false;Game.HasAxe=false;Game.HotbarItems=new[]{"","","","","","","","",""};Game.Health=WorldRules.MaxHealth;
  pl.Position=rc+new Vector3(0,1.55f-rock.Radius*0.55f,1.4f+rock.Radius);pl.Cam.LookAt(rc);await Frames(8);await Draw();Shot("b58-boulder");
  Check(Game.Pickups.AimedBoulder(pl.Cam,WorldSettings.Reach)==rock,"crosshair on a big stone aims it");
  await Frames(3);Check(Game.Ui.ChopBtn.Text=="MINE","button reads MINE on a big stone");
  Game.Chop();Check(Game.Stone==0&&rock.Hits==0&&rock.Node!=null,"bare hands cannot break a big stone");
  Game.HasAxe=true;Game.HotbarItems[0]="axe";Game.SelectedSlot=0;Game.RefreshHud();Game.Chop();Check(Game.Stone==0&&rock.Hits==0,"axe cannot break a big stone either");
  Game.HasAxe=false;Game.HotbarItems[0]="";Game.Wood=Game.PickWoodCost-1;Game.Stone=Game.PickStoneCost;Check(!Game.CraftPickaxe()&&!Game.HasPickaxe,"pickaxe needs wood and stone");
  Game.Wood=5;Game.Stone=5;Check(Game.CraftPickaxe()&&Game.HasPickaxe&&Game.Wood==5-Game.PickWoodCost&&Game.Stone==5-Game.PickStoneCost,"pickaxe crafted, wood and stone spent");
  Check(Game.PickaxeEquipped&&Game.PlayerNode.PickView.Visible&&!Game.PlayerNode.AxeView.Visible,"pickaxe equipped and shown in hand");
  await Frames(6);await Draw();Shot("b58-pickaxe-idle");
  Game.Stone=0;var gains=new System.Collections.Generic.List<int>();
  for(int h=0;h<PickupField.BoulderHits;h++){int s0=Game.Stone;Game.Chop();gains.Add(Game.Stone-s0);if(h==0){pl.UpdateAxe(0.001f);pl.UpdateAxe(0.12f);await Draw();Shot("b58-pickaxe-swing");}await Frames(2);}
  GD.Print("OWSPICK info boulderGains="+string.Join(",",gains));
  Check(gains.All(g=>g>=1&&g<=3)&&rock.Node==null&&Game.Pickups.Picked.Contains(rock.Id),$"big stone breaks after {PickupField.BoulderHits} pickaxe hits, 1-3 stone each, then is gone");
  Check(Game.Health==WorldRules.MaxHealth,"mining costs no health");
  Game.Pickups.Reset(Game.Pickups.Picked);Game.Pickups.Tick(pl.Position,5);Check(!Game.Pickups.Nearby().Any(i=>i.Id==rock.Id),"broken big stone stays gone");
  Check(Game.SaveGame(),"save with pickaxe");var d2=WorldSaveManager.Load(Game.CurrentSavePath);Check(d2.pickaxe==true,"pickaxe round-trips in save");
  Game.HasPickaxe=false;Game.ApplySave(d2,true);Check(Game.HasPickaxe&&Game.InventoryItems.Concat(Game.HotbarItems).Count(x=>x=="pickaxe")==1,"pickaxe restored on load, in exactly one place");
  Game.ApplySave(o,true);Check(!Game.HasPickaxe,"old save gives no pickaxe");
  // screenshots
  Game.Pickups.Reset(null);pl.Position=new Vector3(0,TerrainNoise.HeightAtFar(0,0)+1.65f,0);Game.Pickups.Tick(pl.Position,5);await Frames(4);
  Game.Wood=5;Game.Stone=2;Game.Stick=4;Game.HasAxe=false;Game.HotbarItems=new[]{"wood","stone","stick","","","","","",""};Game.InventoryItems=new string[33];Game.Health=64;Game.RefreshHud();
  Look(stone.Pos+new Vector3(2,0,0),3,1.6f);var st2=Game.Pickups.Nearby().Where(i=>i.Kind=="stone").OrderBy(i=>i.Pos.DistanceSquaredTo(pl.Position)).First();Look(st2.Pos,0.9f,1.2f);await Frames(10);await Draw();Shot("b58-stone-close");
  var ui=Game.Ui.BackpackRoot;Game.HotbarItems=new[]{"wood","","","","","","","",""};Game.InventoryItems=new string[33];Game.RefreshHud();ui.Open();ui.Tab(0);await Frames(6);await Draw();Shot("b58-satchel");
  ui.Tab(1);ui.AxeChoice.EmitSignal(Button.SignalName.Pressed);await Frames(6);await Draw();Shot("b58-axe-recipe");ui.Tab(1);ui.PickChoice.EmitSignal(Button.SignalName.Pressed);await Frames(6);await Draw();Shot("b58-pick-recipe");
  Check(!ui.CraftAxeBtn.Disabled,"axe recipe enabled with wood and stone");
  ui.Hide();Game.Ui.BackpackRoot.Visible=false;
  Game.CurrentWorld.mode=mode;Game.CurrentWorld.difficulty=diff;
  if(orig!=null){using var rf=FileAccess.Open(sp,FileAccess.ModeFlags.Write);rf.StoreBuffer(orig);}else if(sp!=null&&FileAccess.FileExists(sp))DirAccess.RemoveAbsolute(sp);
  GD.Print($"OWSPICKDONE pass={pass} fail={fail}");DirAccess.RemoveAbsolute(path);GetTree().Quit(fail==0?0:1);
 }
}
