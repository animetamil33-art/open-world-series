using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;
public partial class VillageThatchProbe:Node
{
    public Main Game;
    int pass,fail;
    async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool ok,string label){if(ok)pass++;else fail++;GD.Print($"OWSTHATCH {(ok?"PASS":"FAIL")} {label}");}
    static int Tris(Mesh m)=>m.GetFaces().Length/3;
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        bool straw=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstraw")>=0;
        bool masonry=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsmasonry")>=0;
        int baked=0,shortened=0,skipped=0;
        for(ulong h=1;h<100;h++)
        {
            float relief=(h%15)*.13f;
            ulong key=unchecked(h*0x2545f4914f6cdd1dUL);
            var a=Game.Structs.Hut(relief,key,"thatch-probe",true);
            var b=Game.Structs.Hut(relief,key,"thatch-probe",true,(int)h%4);
            if(masonry)
            {
                var wall=Game.Structs.Hut(relief,key,"thatch-probe",true,(int)h%4,true,true);
                var wc=wall.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
                var bc=b.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
                var wm=wall.GetChild<MeshInstance3D>(0).Mesh;var bm=b.GetChild<MeshInstance3D>(0).Mesh;
                if(wm.GetAabb().Position.DistanceTo(bm.GetAabb().Position)>.001f||wm.GetAabb().Size.DistanceTo(bm.GetAabb().Size)>.001f||wm.GetSurfaceCount()!=bm.GetSurfaceCount()||!wc.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size)).SequenceEqual(bc.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size))))Check(false,$"wall bounds, collision or material count changed for {h}");
                wall.Free();
            }
            var ma=a.GetChild<MeshInstance3D>(0).Mesh;var mb=b.GetChild<MeshInstance3D>(0).Mesh;
            int shape=(int)b.GetMeta("roof_style"),extra=Tris(mb)-Tris(ma);
            if(shape==0)skipped++;else if(shape==1)baked++;else shortened++;
            if(straw&&shape>0)
            {
                var legacy=Game.Structs.Hut(relief,key,"thatch-probe",true,(int)h%4,false);
                var lm=legacy.GetChild<MeshInstance3D>(0).Mesh;
                if((int)legacy.GetMeta("roof_style")!=shape||Tris(lm)>=Tris(mb)||lm.GetSurfaceCount()!=mb.GetSurfaceCount())Check(false,$"straw variant {h} changed the roof decision or surfaces");
                legacy.Free();
            }
            var aa=a.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
            var bb=b.GetNode<StaticBody3D>("RuinBody").GetChildren().OfType<CollisionShape3D>();
            bool collision=aa.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size)).SequenceEqual(bb.Select(c=>(c.Position,((BoxShape3D)c.Shape).Size)));
            var la=a.GetChildren().OfType<CrateNode>();var lb=b.GetChildren().OfType<CrateNode>();
            bool loot=la.Select(c=>(c.Key,c.Position,c.LootWood,c.LootStone,c.LootStick)).SequenceEqual(lb.Select(c=>(c.Key,c.Position,c.LootWood,c.LootStone,c.LootStick)));
            bool wasCorner=((key>>58)&1UL)!=0;
            bool shapeOk=extra==(int)b.GetMeta("roof_triangles")&&extra<=StructureField.RoofTriangleCap&&(shape==0?extra==0:extra>0)&&(!wasCorner||shape==0)&&mb.GetSurfaceCount()==ma.GetSurfaceCount();
            if(!shapeOk||!collision||!loot){Check(false,$"hut {h}: shapes={shapeOk}, collision={collision}, loot={loot}");}
            a.Free();b.Free();
        }
        Check(fail==0,"99 sampled hut identities preserve collision and loot, keep the original one surface, and stay within the triangle budget");
        Check(baked>0&&shortened>0&&skipped>0,$"outcomes differ: {baked} repaired, {shortened} shortened, {skipped} roofless in geometry sample");
        var p=Game.PlayerNode;p.SetProcess(false);p.SetPhysicsProcess(false);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;Game.GameMinutes=795;
        StructureField.ClusterSpot(2,5,out float x,out float z,out _,out _,out _,out _);
        float G(Vector2 a)=>Gen10Terrain.HeightD(a.X,a.Y);
        Vector3 Local(Vector2 a,float y)=>new(a.X-(float)WorldOrigin.X,y,a.Y-(float)WorldOrigin.Z);
        var origin=new Vector2(x,z);p.Position=Local(origin,G(origin)+1.7f);
        for(int i=0;i<43;i++){Game.Structs.Tick(p.Position,1);if(i%8==0)await Frame();}
        var group=Game.Structs.FindChildren("Village","Node3D",true,false).OfType<Node3D>()
           .Where(v=>v.GetParent().Name.ToString().StartsWith("Village_")).Select(v=>(v,huts:v.GetChildren().OfType<Node3D>().Select(holder=>holder.GetChildren().OfType<Node3D>().FirstOrDefault(n=>n.HasMeta("roof_baseline"))).Where(hut=>hut!=null).ToArray())).ToArray();
        var roofs=group.SelectMany(a=>a.huts).Where(hut=>(int)hut.GetMeta("roof_style")>0).ToArray();
        Check(roofs.Length>0,"roofed huts appear in the actual seed 41 stream");
        Check(roofs.Select(hut=>(int)hut.GetMeta("roof_tone")).Distinct().Count()>1,"different villages have different thatch tones in the stream");
        foreach(var a in group)GD.Print($"OWSTHATCH village={a.v.GetParent().Name} styles={string.Join(',',a.huts.Select(hut=>(int)hut.GetMeta("roof_style")))}");
        if(roofs.Length>0&&DisplayServer.GetName()!="headless")
        {
            var chosen=group.Where(a=>a.huts.Any(hut=>(int)hut.GetMeta("roof_style")==2)).OrderByDescending(a=>a.huts.Count(hut=>(int)hut.GetMeta("roof_style")>0)).FirstOrDefault();
            if(chosen.huts==null){Check(false,"desktop stream has a damaged thatch example");GetTree().Quit(1);return;}
            var damaged=chosen.huts.First(hut=>(int)hut.GetMeta("roof_style")==2);
            var hutAt=damaged.GetParent<Node3D>();
            var mid=chosen.v.GlobalPosition;var c=new Vector2(mid.X+(float)WorldOrigin.X,mid.Z+(float)WorldOrigin.Z);
            var stream=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            Vector2 V(Vector3 a)=>new(a.X+(float)WorldOrigin.X,a.Z+(float)WorldOrigin.Z);
            var dir=(V(hutAt.GlobalPosition)-c).Normalized();
            var scenes=(masonry?group.SelectMany(a=>a.huts).ToArray():roofs).Select(hut=>(inst:hut.GetChild<MeshInstance3D>(0),before:hut.GetMeta("roof_baseline").AsGodotObject() as Mesh)).ToArray();
            var meshes=scenes.Select(s=>s.inst.Mesh).ToArray();
            var terrainView=c+dir.Rotated(.48f)*31f;
            p.Position=Local(terrainView,G(terrainView)+1.72f);
            for(int i=0;i<270;i++){await Frame();if(i>18&&stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)))break;}
            Check(stream.Settled&&stream.HasCompleteCoverage(new(p.X,p.Z)),"wide village view has complete terrain coverage");
            GD.Print($"OWSTHATCH selection={chosen.v.GetParent().Name} meshes={scenes.Length} triangles={scenes.Sum(s=>Tris(s.before))}->{meshes.Sum(Tris)}");
            // Same camera and scene, swapping only the hut meshes. Hold any simulation
            // that could step culling counts while the renderer warms after each swap.
            foreach(var body in Game.Structs.FindChildren("*","Node3D",true,false))
                if(body is VillageWalker||body is VillageAnimal){body.SetProcess(false);body.SetPhysicsProcess(false);}
            async Task Shot(string label,Vector3 camera,Vector3 target,bool save)
            {
                p.Cam.GlobalPosition=camera;p.Cam.Fov=Player.BaseFov;p.Cam.LookAt(target);
                var draws=new List<ulong>();var tris=new List<ulong>();
                for(int i=0;i<10;i++)
                {
                    await Frame();if(i<5)continue;
                    draws.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
                    tris.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
                }
                GD.Print($"OWSTHATCH RENDER {label} draws={draws.OrderBy(i=>i).ElementAt(2)} primitives={tris.OrderBy(i=>i).ElementAt(2)} drawRange={draws.Min()}..{draws.Max()} primitiveRange={tris.Min()}..{tris.Max()}");
                if(save){using var im=Game.GetViewport().GetTexture().GetImage();im.SavePng($"/downloads/{(masonry?"b116":straw?"b115":"b113")}-{label}.png");}
            }
            var camera=Local(terrainView,G(terrainView)+1.72f);
            var target=Local(c,G(c)+1.6f);
            for(int i=0;i<scenes.Length;i++)scenes[i].inst.Mesh=scenes[i].before;
            await Shot("wide-before",camera,target,straw||masonry);
            for(int i=0;i<scenes.Length;i++)scenes[i].inst.Mesh=meshes[i];
            await Shot("wide",camera,target,true);
            await Shot("wide-alt",Local(c-dir.Rotated(.48f)*32f,G(c)+2.75f),target,true);
            var at=hutAt.GlobalPosition;
            var front=hutAt.GlobalBasis.Z;var side=hutAt.GlobalBasis.X;
            await Shot("damaged",at+front*7.1f+side*5.8f+Vector3.Up*2.5f,at+Vector3.Up*2.3f,true);
            var close=at+front*4.4f-side*7.8f+Vector3.Up*2.9f;var closeTarget=at+Vector3.Up*2.6f;
            await Shot("damaged-alt",close,closeTarget,true);
            if(straw||masonry)
            {
                for(int i=0;i<scenes.Length;i++)scenes[i].inst.Mesh=scenes[i].before;
                await Shot("damaged-before",close,closeTarget,true);
                for(int i=0;i<scenes.Length;i++)scenes[i].inst.Mesh=meshes[i];
            }
        }
        GD.Print($"OWSTHATCHDONE pass={pass} fail={fail}");GetTree().Quit(fail==0?0:1);
    }
}
