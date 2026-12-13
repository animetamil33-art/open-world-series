using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillageCenterProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string label){if(ok)pass++;else fail++;GD.Print($"OWSCENTRE {(ok?"PASS":"FAIL")} {label}");}
    static object[] Shapes(Node3D a)=>a.GetNode<StaticBody3D>("Solid").GetChildren().OfType<CollisionShape3D>().Select(c=>(object)(c.Position,((BoxShape3D)c.Shape).Size)).ToArray();
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        var p=Game.PlayerNode;p.SetProcess(false);p.SetPhysicsProcess(false);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=820;
        foreach(bool well in new[]{true,false})
        {
            var a=well?StructureField.Well(173,false):StructureField.Yard(173,false);
            var b=well?StructureField.Well(173):StructureField.Yard(173);
            Check(Shapes(a).SequenceEqual(Shapes(b)),$"{a.Name} collision boxes identical");
            var am=a.GetChild<MeshInstance3D>(0).Mesh;var bm=b.GetChild<MeshInstance3D>(0).Mesh;
            Check(b.GetChildCount()==2&&bm.GetSurfaceCount()==1&&bm.GetFaces().Length>am.GetFaces().Length,$"{a.Name} details stay in one visual surface with no extra nodes");
            GD.Print($"OWSCENTRE {a.Name} triangles {am.GetFaces().Length/3}->{bm.GetFaces().Length/3}");a.Free();b.Free();
        }
        StructureField.ClusterSpot(2,5,out float x,out float z,out _,out _,out _,out _);
        float H(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
        Vector3 L(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
        var at=new Vector2(x,z);p.Position=L(at,H(at)+1.7f);
        for(int i=0;i<43;i++){Game.Structs.Tick(p.Position,1);if(i%8==0)await Frame();}
        var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
        foreach(string name in new[]{"Yard","Well"})
        {
            var options=Game.Structs.FindChildren(name,"Node3D",true,false).OfType<Node3D>().Where(s=>s.GetParent().GetParent().Name=="Village").ToArray();
            Check(options.Length>0,$"seed 41 streamed a real {name}");
            if(options.Length==0||DisplayServer.GetName()=="headless")continue;
            var node=options.OrderBy(v=>v.GlobalPosition.DistanceSquaredTo(p.Position)).First();
            var a=node.GlobalPosition;var c=new Vector2(a.X+(float)WorldOrigin.X,a.Z+(float)WorldOrigin.Z);
            var forward=name=="Yard"?new Vector2(.54f,1).Normalized():new Vector2(.68f,1).Normalized();
            var q=c+forward*22f;
            p.Position=L(q,H(q)+1.70f);
            for(int k=0;k<240;k++){await Frame();if(k>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)))break;}
            Check(stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)),$"{name} view has complete terrain");
            GD.Print($"OWSCENTRE shot {name} {node.GetParent().GetParent().GetParent().Name}");
            for(int k=0;k<2;k++)
            {
                q=c+forward*(k==0?22f:(name=="Yard"?10f:5.7f));
                p.Cam.GlobalPosition=L(q,H(q)+1.70f);p.Cam.Fov=Player.BaseFov;p.Cam.LookAt(a+Vector3.Up*.82f);
                for(int f=0;f<6;f++)await Frame();
                using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/b114-{name.ToLowerInvariant()}-{k}.png");
            }
        }
        GD.Print($"OWSCENTREDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
