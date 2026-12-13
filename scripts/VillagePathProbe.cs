using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillagePathProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string label){if(ok)pass++;else fail++;GD.Print($"OWSPATH {(ok?"PASS":"FAIL")} {label}");}
    float H(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
    Vector3 L(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);

    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=800;
        var p=Game.PlayerNode;p.SetProcess(false);p.SetPhysicsProcess(false);
        StructureField.ClusterSpot(-7,1,out float x,out float z,out _,out _,out _,out _);
        var home=new Vector2(x,z);
        void Teleport(Vector2 at)=>p.Position=L(at,H(at)+1.70f);
        async Task Settle(int frames){for(int k=0;k<frames;k++){Game.Structs.Tick(p.Position,1);if(k%8==0)await Frame();}}

        // Walk the probe across neighbouring clusters so several villages build, and keep the
        // per-entrance clearance counts that StructureField records for each link.
        Teleport(home);await Settle(48);
        for(int k=1;k<=4;k++){Teleport(home+new Vector2(k*480,0));await Settle(40);}
        for(int k=1;k<=4;k++){Teleport(home+new Vector2(0,k*480));await Settle(40);}
        Teleport(home);await Settle(60);

        GD.Print($"OWSPATH trunks_cleared={Game.Structs.EntranceTrunksCleared} entrances_with_band={StructureField.EntranceCleared.Count}");
        foreach(var kv in StructureField.EntranceCleared.OrderByDescending(t=>t.Value)) GD.Print($"OWSENTRANCEBANDCOUNT {kv.Key} cleared={kv.Value}");
        Game.Streamer.ReportTrunksNear(StructureField.DistanceToEntrance,10f);

        foreach(var e0 in Game.Structs.FindChildren("Entrance_*","Node3D",true,false).OfType<Node3D>())
        {
            if(!e0.HasMeta("entrance_points"))continue;
            var a0=e0.GetMeta("entrance_points").AsVector2Array();var v0=e0.GetParent<Node3D>().GlobalPosition;
            var c0=new Vector2(v0.X+(float)WorldOrigin.X,v0.Z+(float)WorldOrigin.Z);
            var poly0=new Vector2[a0.Length];for(int n=0;n<a0.Length;n++)poly0[n]=c0+a0[n];
            GD.Print($"OWSBAND {e0.Name} cleared={StructureField.EntranceCleared.GetValueOrDefault(e0.Name)}");
            foreach(var t in Game.Streamer.TrunkList())
            {
                float d=StructureField.DistanceToPoly(t.at,poly0);
                if(d<25f) GD.Print($"OWSBANDTRUNK {e0.Name} id={t.id} model={t.model} d={d:F2} in_corridor={StructureField.InAnyCorridor(t.at)} at=({t.at.X:F1},{t.at.Y:F1})");
            }
        }
        foreach(var e0 in Game.Structs.FindChildren("Entrance_*","Node3D",true,false).OfType<Node3D>())
        {
            if(!e0.HasMeta("entrance_points"))continue;
            var a0=e0.GetMeta("entrance_points").AsVector2Array();var v0=e0.GetParent<Node3D>().GlobalPosition;
            var c0=new Vector2(v0.X+(float)WorldOrigin.X,v0.Z+(float)WorldOrigin.Z);
            var A=c0+a0[0];var B=c0+a0[^1];var axis=(B-A);
            float len=axis.Length();axis/=len;
            var side=new Vector2(-axis.Y,axis.X);
            GD.Print($"OWSAXIS {e0.Name} A=({A.X:F1},{A.Y:F1}) B=({B.X:F1},{B.Y:F1}) axis=({axis.X:F3},{axis.Y:F3}) len={len:F2}");
            foreach(var t in Game.Streamer.TrunkList())
            {
                var rel=t.at-A;float along=rel.Dot(axis);float lat=rel.Dot(side);
                if(Mathf.Abs(along)<40f&&Mathf.Abs(lat)<25f)
                    GD.Print($"OWSAXIS {e0.Name} id={t.id} model={t.model} along={along:F2} lat={lat:F2} at=({t.at.X:F1},{t.at.Y:F1})");
            }
        }
        var all=Game.Structs.FindChildren("Entrance_*","Node3D",true,false).OfType<Node3D>().Where(e=>e.HasMeta("entrance_points")).ToArray();
        Check(all.Length>0,"at least one live connector at the home village");
        foreach(var e in all)
        {
            var a=e.GetMeta("entrance_points").AsVector2Array();var huts=e.GetMeta("entrance_huts").AsVector2Array().ToList();
            var v=e.GetParent<Node3D>().GlobalPosition;var centre=new Vector2(v.X+(float)WorldOrigin.X,v.Z+(float)WorldOrigin.Z);
            var kind=(StructureField.ClusterKind)(int)e.GetMeta("entrance_kind");
            Check(a.All(t=>StructureField.EntranceClear(centre,t,kind,huts))&&a.Zip(a.Skip(1),(q,r)=>q.DistanceTo(r)).Max()<1.1f,"connector centerline is dry, clear and continuous");
            Check(e.GetChildCount()==1&&e.GetChild(0) is MeshInstance3D,"connector stays one visual mesh with no collider");
            var poly=new Vector2[a.Length];for(int n=0;n<a.Length;n++)poly[n]=centre+a[n];
            int inBand=Game.Streamer.TrunksNear(StructureField.InAnyCorridor);
            Check(inBand==0,$"no forest trunk inside the sightline corridor at {e.Name} (found {inBand})");
        }

        if(all.Length==0||DisplayServer.GetName()=="headless"){GD.Print($"OWSPATHDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);return;}
        var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
        var ordered=all.OrderByDescending(t=>StructureField.EntranceCleared.GetValueOrDefault(t.Name)).ToArray();
        foreach(var e in ordered.Take(2))
        {
            var pts=e.GetMeta("entrance_points").AsVector2Array();var v=e.GetParent<Node3D>().GlobalPosition;
            var c=new Vector2(v.X+(float)WorldOrigin.X,v.Z+(float)WorldOrigin.Z);
            var from=c+pts[0];var inward=e.GetMeta("entrance_inward").AsVector2();
            var near=from-inward*4.5f;var far=c+(near-c).Normalized()*31f;
            var tag=e==ordered[0]?"":"other-";
            Teleport(near);
            for(int k=0;k<300;k++){await Frame();if(k>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.Position.X,p.Position.Z)))break;}
            Check(stream.Settled&&stream.HasCompleteCoverage(new(p.Position.X,p.Position.Z)),$"complete terrain at {e.Name}");
            GD.Print($"OWSPATH selected {e.GetParent().Name}/{e.Name} cleared={StructureField.EntranceCleared.GetValueOrDefault(e.Name)} first={pts[0]} last={pts[^1]} count={pts.Length}");
            foreach(var item in new[]{(Name:"approach",At:near,Target:c+pts[^1]),(Name:"wide",At:far,Target:c)})
            {
                p.Cam.GlobalPosition=L(item.At,H(item.At)+1.70f);p.Cam.Fov=Player.BaseFov;p.Cam.LookAt(L(item.Target,H(item.Target)+.70f));
                for(int k=0;k<6;k++)await Frame();
                using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/b119-{tag}{item.Name}-after.png");
            }
        }
        GD.Print($"OWSPATHDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
