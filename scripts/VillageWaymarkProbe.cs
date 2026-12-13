using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

public partial class VillageWaymarkProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task F()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string fact){if(ok)pass++;else fail++;GD.Print($"OWSMARK {(ok?"PASS":"FAIL")} {fact}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=730;
        var p=Game.PlayerNode;p.SetProcess(false);
        StructureField.ClusterSpot(-7,1,out float cx,out float cz,out _,out _,out _,out _);
        Vector3 L(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
        float G(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
        var c=new Vector2(cx,cz);
        p.Position=L(c,G(c)+1.7f);
        for(int i=0;i<48;i++){Game.Structs.Tick(p.Position,1);if(i%7==0)await F();}
        var marks=Game.Structs.FindChildren("VillageWaymark","Node3D",true,false).OfType<Node3D>().ToList();
        Check(marks.Count>0,"at least one live sign on a real village entrance");
        foreach(var s in marks)
        {
            var v=s.GetParent<Node3D>();
            var o=new Vector2(v.GlobalPosition.X+(float)WorldOrigin.X,v.GlobalPosition.Z+(float)WorldOrigin.Z);
            var site=new Vector2(s.Position.X,s.Position.Z);
            var huts=s.GetMeta("waymark_huts").AsVector2Array().ToList();
            var links=s.GetMeta("waymark_route").AsVector2Array();
            var dir=s.GetMeta("waymark_hut_dir").AsVector2();
            var road=s.GetMeta("waymark_road_dir").AsVector2();
            Check(StructureField.WaymarkClear(o,site,(StructureField.ClusterKind)(int)s.GetMeta("waymark_kind"),huts,StructureField.RestPaths(v,huts)),"sign clears all footpaths and every hut footprint");
            Check(new Vector2(s.Basis.X.X,s.Basis.X.Z).Dot(dir)>.999f && dir.Dot(links[^1]-links[0])>0f && (road==Vector2.Zero||road.Dot(dir)<-.999f),"physical arrows align with their real village approach");
            Check(s.GetChildCount()==1 && s.GetChild(0) is MeshInstance3D,"one decorative mesh with no collision or text");
            GD.Print($"OWSMARK {v.Name} SITE={site} roadIcon={road!=Vector2.Zero}");
        }
        if(marks.Count>0 && DisplayServer.GetName()!="headless")
        {
            var s=marks.OrderByDescending(v=>v.GetMeta("waymark_road_dir").AsVector2()!=Vector2.Zero).First();
            var a=s.GlobalPosition;
            var q=new Vector2(a.X+(float)WorldOrigin.X,a.Z+(float)WorldOrigin.Z);
            var n=s.Basis.Z;
            var view=q+new Vector2(n.X,n.Z)*3.25f;
            p.Position=L(view,G(view)+1.65f);
            var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            for(int k=0;k<250;k++){await F();if(k>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)))break;}
            p.Cam.Fov=63;p.Cam.LookAt(a+Vector3.Up*1.12f);
            for(int i=0;i<7;i++)await F();
            using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng("/downloads/b110-village-sign.png");
        }
        GD.Print($"OWSMARKDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
