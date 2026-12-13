using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

public partial class VillageLifeProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    void Check(bool pass,string fact)
    {if(pass)passes++;else errors++;GD.Print($"OWSLIFE {(pass?"PASS":"FAIL")} {fact}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover(); Game.CurrentWorld.clockRunning=false;Game.GameMinutes=700;
        var p=Game.PlayerNode; p.SetProcess(false);
        StructureField.ClusterSpot(-8,0,out float x,out float z,out _,out _,out _,out _);
        var centre=new Vector2(x,z);
        Vector3 Local(Vector2 v,float h) => new(v.X-(float)WorldOrigin.X,h,v.Y-(float)WorldOrigin.Z);
        float G(Vector2 w)=>Gen10Terrain.HeightD(w.X,w.Y);
        p.Position=Local(centre+Vector2.Down*19f,G(centre+Vector2.Down*19f)+WorldSettings.EyeHeight);
        for(int i=0;i<40;i++){Game.Structs.Tick(p.Position,1); if(i%6==0)await F();}
        var root=Game.Structs.GetNodeOrNull<Node3D>("Village_-8_0/Village/VillageLife");
        Check(root!=null,"seed-7 yard village streamed");
        if(root==null){GetTree().Quit(1);return;}
        var villagers=root.GetChildren().OfType<VillageWalker>().ToArray();
        var animals=root.GetChildren().OfType<VillageAnimal>().ToArray();
        var kind=(StructureField.ClusterKind)(int)root.GetMeta("life_kind");
        var huts=root.GetMeta("life_huts").AsVector2Array().ToList();
        GD.Print($"OWSLIFE site={centre} kind={kind} villagers={villagers.Length} animals={string.Join(',',animals.Select(a=>a.Name.ToString()))}");
        foreach(var v in villagers)GD.Print($"OWSLIFE {v.Name} route {string.Join(';',v.Route)}");
        foreach(var a in animals)GD.Print($"OWSLIFE {a.Name} home={a.Home} R={a.SafePatchRadius}");
        Check(villagers.Length==2 && animals.Any(a=>a.Name=="Cow")&&animals.Any(a=>a.Name=="Goat")&&animals.Any(a=>a.Name=="Hen1"),"two villagers plus cow, goat and hen are present");
        Check(!root.FindChildren("*","CollisionObject3D",true,false).Any(),"no collision objects in any villager or animal");
        bool routes=villagers.Length>0;
        foreach(var v in villagers)
            for(int j=0;j<v.Route.Length;j++)for(int k=0;k<=60;k++)
                routes &= StructureField.LifeClear(centre,v.Route[j].Lerp(v.Route[(j+1)%v.Route.Length],k/60f),kind,huts,.45f);
        Check(routes,"whole villager loops stay dry and clear of huts, well and fences at 60 samples per segment");
        bool graphical=DisplayServer.GetName()!="headless";
        if(!graphical)
        {
        var old=animals.Select(a=>a.Position).ToArray();
        var starts=villagers.Select(a=>a.Position).ToArray();
        for(int i=0;i<480;i++)await F();
        Check(villagers.All(v=>starts.Contains(v.Position)==false && v.Turns>0),"both villagers walk and turn on the loops");
        Check(animals.All(a=>!old.Contains(a.Position)),"cow, goat and hens move after their pauses");
        Check(animals.All(a=>Mathf.Abs(a.GlobalPosition.Y-G(centre+new Vector2(a.Position.X,a.Position.Z)))<.04f)
            && villagers.All(a=>Mathf.Abs(a.GlobalPosition.Y-G(centre+new Vector2(a.Position.X,a.Position.Z)))<.04f),"actors stay grounded on the actual terrain");
        if(villagers.Length>0)
        {
            var v=villagers[0]; var facing=-v.Basis.Z;
            var stop=v.GlobalPosition+facing*.72f;
            p.Position=new Vector3(stop.X,v.GlobalPosition.Y+WorldSettings.EyeHeight,stop.Z);
            for(int i=0;i<4;i++)await F();
            var was=v.Position;
            for(int i=0;i<30;i++)await F();
            Check(v.WaitingForPlayer&&v.Position.DistanceTo(was)<.03f,"villager stops instead of walking into the player");
        }
        }
        if(graphical)
        {
            var streamer=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            for(int i=0;i<2;i++)
            {
                var stand=centre+new[]{new Vector2(-6.3f,11f),new Vector2(10.3f,11.8f)}[i];
                p.Position=Local(stand,G(stand)+4.3f);
                for(int n=0;n<280;n++){await F(); if(n>18&&streamer.Settled&&streamer.HasCompleteCoverage(new(p.X,p.Z)))break;}
                p.Cam.Fov=70; p.Cam.LookAt(Local(centre,G(centre)+.5f));
                for(int n=0;n<7;n++)await F();
                using var image=Game.GetViewport().GetTexture().GetImage(); image.SavePng($"/downloads/b107-village-{i}.png");
            }
        }
        GD.Print($"OWSLIFEDONE pass={passes} fail={errors}"); GetTree().Quit(errors==0?0:1);
    }
}
