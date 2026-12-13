using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillageRoofProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string label){if(ok)pass++;else fail++;GD.Print($"OWSTOP {(ok?"PASS":"FAIL")} {label}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        for(ulong h=2;h<10;h+=7)
        {
            var a=Game.Structs.Hut(1.22f,h==2?h:h|(1UL<<58),"roof-probe");
            var b=Game.Structs.Hut(1.22f,h==2?h:h|(1UL<<58),"roof-probe",true);
            var ma=a.GetChild<MeshInstance3D>(0).Mesh.SurfaceGetArrays(0);
            var mb=b.GetChild<MeshInstance3D>(0).Mesh.SurfaceGetArrays(0);
            var va=ma[(int)Mesh.ArrayType.Vertex].AsVector3Array();var vb=mb[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var na=ma[(int)Mesh.ArrayType.Normal].AsVector3Array();var nb=mb[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var ca=ma[(int)Mesh.ArrayType.Color].AsColorArray();var cb=mb[(int)Mesh.ArrayType.Color].AsColorArray();
            Check(va.SequenceEqual(vb)&&na.SequenceEqual(nb),"unchanged mesh geometry and normals");
            var diff=Enumerable.Range(0,ca.Length).Where(i=>ca[i]!=cb[i]).ToArray();
            Check(diff.Length>0&&diff.All(i=>na[i].Dot(Vector3.Up)>.999f),"only upward faces differ");
            var aa=a.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
            var bb=b.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
            Check(aa.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size)).SequenceEqual(bb.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size))),"unchanged collision boxes");
            a.Free();b.Free();
        }
        if(DisplayServer.GetName()!="headless")
        {
            bool before=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsroofbefore")>=0;
            Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=820;
            var p=Game.PlayerNode;p.SetProcess(false);p.SetPhysicsProcess(false);
            if(!StructureField.ClusterSpot(2,5,out float x,out float z,out _,out _,out _,out _)){GetTree().Quit(1);return;}
            Vector3 Local(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
            float Ground(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
            var c=new Vector2(x,z);
            var choices=Enumerable.Range(0,24).Select(k=>c+Vector2.Right.Rotated(k*Mathf.Tau/24f)*94f)
                .Where(v=>!Gen10Terrain.WetD(v.X,v.Y)).Select(v=>new { v= v, delta=Ground(v)-Ground(c) })
                .OrderByDescending(o=>o.delta>=1.8f&&o.delta<=10f).ThenBy(o=>Mathf.Abs(o.delta-7f)).ToArray();
            var view=choices[0].v;
            p.Position=Local(view,Mathf.Max(Ground(view)+1.68f,Ground(c)+13f));
            for(int k=0;k<40;k++){Game.Structs.Tick(p.Position,1);if(k%8==0)await Frame();}
            var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            for(int k=0;k<270;k++){await Frame();if(k>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)))break;}
            Check(stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)),"complete terrain at wide view");
            Check(Game.Structs.GetNodeOrNull("Village_2_5/Village")!=null,"a real village at the target coordinate");
            p.Cam.Fov=Player.BaseFov;
            for(int k=0;k<4;k++)
            {
                var q=c+Vector2.Right.Rotated(k*Mathf.Tau/4f)*75f;
                p.Cam.GlobalPosition=Local(q,Ground(c)+14f);
                p.Cam.LookAt(Local(c,Ground(c)+.65f));
                GD.Print($"OWSTOP VIEW angle={k} distance={q.DistanceTo(c):F1}m FOV={p.Cam.Fov}");
                for(int f=0;f<5;f++)await Frame();
                using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/b112-wide-{(before?"before":"after")}-{k}.png");
            }
        }
        GD.Print($"OWSTOPDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
