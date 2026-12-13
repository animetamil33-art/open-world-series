using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillageRestProbe:Node
{
    public Main Game;
    public bool Yard;
    int passes,fails;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string text){if(ok)passes++;else fails++;GD.Print($"OWSREST {(ok?"PASS":"FAIL")} {text}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=775;
        var p=Game.PlayerNode;p.SetProcess(false);
        StructureField.ClusterSpot(-8,0,out float x,out float z,out _,out _,out _,out _);
        if(Yard)
        {
            var targets=(from j in Enumerable.Range(-7,15) from i in Enumerable.Range(-7,15) orderby i*i+j*j select new Vector2I(i,j));
            foreach(var t in targets)
                if(StructureField.ClusterSpot(t.X,t.Y,out x,out z,out _,out _,out _,out _))break;
            Check(WorldSeedManager.Current==41,"the actual scene uses seed 41");
            var meshes=Enumerable.Range(0,8).Select(StructureField.RestMesh).ToArray();
            Check(meshes.All(m=>m.GetFaces().All(v=>new Vector2(v.X,v.Z).Length()<=StructureField.RestRadius)),"every design fits the dry clearance envelope");
            Check(meshes.Distinct().Count()==8 && Enumerable.Range(0,8).All(i=>StructureField.RestMesh(i)==meshes[i]),"eight stable cached mesh variants");
        }
        var origin=new Vector2(x,z);
        Vector3 Local(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
        float Height(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
        p.Position=Local(origin,Height(origin)+WorldSettings.EyeHeight);
        for(int k=0;k<37;k++){Game.Structs.Tick(p.Position,1);if(k%8==0)await Frame();}
        var all=Game.Structs.FindChildren("RestSpot","Node3D",true,false).OfType<Node3D>().ToList();
        Check(all.Count>0,"the live village ring has a dry rest spot");
        if(all.Count==0){GetTree().Quit(1);return;}
        if(Yard)
        {
            Check(all.Select(s=>((int)s.GetMeta("rest_design"))&3).Distinct().Count()>1,"different prop families in the same live seed");
            GD.Print("OWSYARD "+string.Join(" ",all.Select(s=>$"{s.GetParent().Name}={s.GetMeta("rest_design")}")));
        }
        foreach(var s in all)
        {
            var village=s.GetParent<Node3D>();var vp=village.GlobalPosition;
            var centre=new Vector2(vp.X+(float)WorldOrigin.X,vp.Z+(float)WorldOrigin.Z);
            var huts=s.GetMeta("rest_huts").AsVector2Array().ToList();
            var kind=(StructureField.ClusterKind)(int)s.GetMeta("rest_kind");
            var pt=new Vector2(s.Position.X,s.Position.Z);
            var walks=StructureField.RestPaths(village,huts);
            Check(StructureField.RestCandidate(centre,pt,kind,huts,walks),$"{village.Name} is off hut footprints, walk ribbons and entrance links, on dry level ground");
            var mesh=s.GetChild<MeshInstance3D>(0).Mesh;
            Check(mesh.GetFaces().All(v=>new Vector2(v.X,v.Z).Length()<=StructureField.RestRadius) && s.GetChildCount()==1,
                "all prop vertices stay inside the clearance radius; no colliders");
        }
        if(DisplayServer.GetName()!="headless")
        {
            var s=all.OrderByDescending(v=>Yard && (((int)v.GetMeta("rest_design"))&3)==2).ThenBy(v=>v.GlobalPosition.DistanceSquaredTo(p.Position)).First();
            GD.Print($"OWSYARDSHOT {s.GetParent().Name} design={s.GetMeta("rest_design")}");var pos=s.GlobalPosition;
            var q=new Vector2(pos.X+(float)WorldOrigin.X,pos.Z+(float)WorldOrigin.Z);
            var fw=s.Basis.Z;var heading=new Vector2(fw.X,fw.Z);
            var side=new Vector2(-heading.Y,heading.X);
            var view=q+heading*4.8f-side*1.4f;
            p.Position=Local(view,Height(view)+2.25f);
            var streamer=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            for(int k=0;k<240;k++){await Frame();if(k>18&&streamer.Settled&&streamer.HasCompleteCoverage(new(p.X,p.Z)))break;}
            if(Yard)Check(streamer.Settled&&streamer.HasCompleteCoverage(new(p.X,p.Z)),"desktop view has complete terrain coverage");
            for(int k=0;k<2;k++)
            {
                view=q+heading*4.8f+side*(k==0?-1.85f:2.05f);
                p.Position=Local(view,Height(view)+2.08f);
                p.Cam.LookAt(pos+Vector3.Up*.40f);
                for(int f=0;f<6;f++)await Frame();
                using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng(Yard?$"/downloads/b111-yard-seed41-{k}.png":$"/downloads/b109-rest-spot-{k}.png");
            }
        }
        GD.Print($"OWSRESTDONE pass={passes} fail={fails}");GetTree().Quit(fails==0?0:1);
    }
}
