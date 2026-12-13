using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillagePathProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string label){if(ok)pass++;else fail++;GD.Print($"OWSPATH {(ok?"PASS":"FAIL")} {label}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=800;
        var p=Game.PlayerNode;p.SetProcess(false);p.SetPhysicsProcess(false);
        StructureField.ClusterSpot(-7,1,out float x,out float z,out _,out _,out _,out _);
        var at=new Vector2(x,z);
        float H(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
        Vector3 L(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
        p.Position=L(at,H(at)+1.70f);
        for(int k=0;k<48;k++){Game.Structs.Tick(p.Position,1);if(k%8==0)await Frame();}
        var all=Game.Structs.FindChildren("Entrance_*","Node3D",true,false).OfType<Node3D>().Where(e=>e.HasMeta("entrance_points")).ToArray();
        Check(all.Length>0,"at least one live connector in seed 7");
        foreach(var e in all)
        {
            var a=e.GetMeta("entrance_points").AsVector2Array();var huts=e.GetMeta("entrance_huts").AsVector2Array().ToList();
            var v=e.GetParent<Node3D>().GlobalPosition;var centre=new Vector2(v.X+(float)WorldOrigin.X,v.Z+(float)WorldOrigin.Z);
            var kind=(StructureField.ClusterKind)(int)e.GetMeta("entrance_kind");
            Check(a.All(t=>StructureField.EntranceClear(centre,t,kind,huts))&&a.Zip(a.Skip(1),(q,r)=>q.DistanceTo(r)).Max()<1.1f,"connector centerline is dry, clear and continuous");
            Check(e.GetChildCount()==1&&e.GetChild(0) is MeshInstance3D,"connector stays one visual mesh with no collider");
        }
        int inBand=Game.Streamer.TrunksNear(q=>StructureField.NearEntrance(q,StructureField.EntranceTrunkRadius));
        bool noclear=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsnoclear")>=0;
        GD.Print($"OWSPATH trunks_cleared={Game.Structs.EntranceTrunksCleared} in_band={inBand} noclear={noclear}");
        Game.Streamer.ReportTrunksNear(StructureField.DistanceToEntrance,9f);
        Check(noclear||inBand==0,$"no forest trunk inside the 2 m entrance band (found {inBand})");
        if(all.Length>0&&DisplayServer.GetName()!="headless")
        {
            var e=all.OrderByDescending(t=>t.GetMeta("entrance_connected").AsBool()).First();
            var pts=e.GetMeta("entrance_points").AsVector2Array();var v=e.GetParent<Node3D>().GlobalPosition;
            var c=new Vector2(v.X+(float)WorldOrigin.X,v.Z+(float)WorldOrigin.Z);
            var from=c+pts[0];var inward=e.GetMeta("entrance_inward").AsVector2();
            var near=from-inward*4.5f; var far=c+(near-c).Normalized()*31f;
            var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            p.Position=L(near,H(near)+1.70f);
            for(int k=0;k<260;k++){await Frame();if(k>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)))break;}
            Check(stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)),"complete terrain at approach");
            bool before=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owspathbefore")>=0;

            GD.Print($"OWSPATH selected {e.GetParent().Name}/{e.Name} first={pts[0]} last={pts[^1]} count={pts.Length}");
            foreach(var item in new[]{(Name:before?"approach-old":"approach",At:near,Target:c+pts[^1]),(Name:before?"wide-old":"wide",At:far,Target:c),(Name:before?"join-old":"join",At:c+pts[pts.Length/3],Target:c+pts[^1])})
            {
                p.Cam.GlobalPosition=L(item.At,H(item.At)+1.70f);p.Cam.Fov=Player.BaseFov;p.Cam.LookAt(L(item.Target,H(item.Target)+.70f));
                for(int k=0;k<6;k++)await Frame();
                using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/b118-{item.Name}-{(noclear?"before":"after")}.png");
            }
        }
        GD.Print($"OWSPATHDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
