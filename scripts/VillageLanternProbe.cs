using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

public partial class VillageLanternProbe : Node
{
    public Main Game;
    int fails, passes;
    async Task Frames(int count)
    {for(int i=0;i<count;i++) await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
    void Check(bool value, string text){if(value)passes++;else fails++;GD.Print($"OWSLAMP {(value?"PASS":"FAIL")} {text}");}
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);Game.DropSpawnCover();Game.CurrentWorld.clockRunning=false;
        var p=Game.PlayerNode;p.SetProcess(false);
        bool photo=DisplayServer.GetName()!="headless";
        StructureField.ClusterSpot(-8,0,out float x,out float z,out _,out _,out _,out _);
        Vector3 L(Vector2 q,float y)=>new(q.X-(float)WorldOrigin.X,y,q.Y-(float)WorldOrigin.Z);
        float G(Vector2 q)=>Gen10Terrain.HeightD(q.X,q.Y);
        var c=new Vector2(x,z);
        p.Position=L(c,G(c)+WorldSettings.EyeHeight);
        for(int i=0;i<37;i++){Game.Structs.Tick(p.Position,1);if(i%8==0)await Frames(1);}
        var v=Game.Structs.GetNodeOrNull<Node3D>("Village_-8_0/Village");
        var all=v?.FindChildren("DoorLantern","Node3D",true,false).OfType<VillageLantern>().ToArray() ?? System.Array.Empty<VillageLantern>();
        Check(all.Length>=2 && all.Length<=3,"one entrance lantern per standing village hut");
        if(all.Length==0){GetTree().Quit(1);return;}
        Check(all.All(a=>a.FindChildren("*","CollisionObject3D",true,false).Count==0),"lanterns do not block doorways or walks");
        async Task At(int minute){Game.GameMinutes=minute;await Frames(15);}
        if(!photo)
        {
            await At(720); Check(all.All(a=>!a.Lit),"all lights off at noon");
            await At(1115); Check(all.All(a=>a.Lit),"all nearby lamps lit by dusk");
            await At(15); Check(all.All(a=>a.Lit),"lit after the clock passes midnight");
            await At(400); Check(all.All(a=>!a.Lit),"all off after dawn");
        }
        else
        {
            var c0=c+new Vector2(-6.3f,11f);
            p.Position=L(c0,G(c0)+4.3f);
            var streamer=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            for(int k=0;k<240;k++){await Frames(1);if(k>18&&streamer.Settled&&streamer.HasCompleteCoverage(new(p.X,p.Z)))break;}
            await At(1140);
            for(int i=0;i<all.Length;i++)
            {
                var a=all[i]; var pos=a.GlobalPosition;
                Vector2 target=new(pos.X+(float)WorldOrigin.X,pos.Z+(float)WorldOrigin.Z);
                var heading=(c-target).Normalized();var side=new Vector2(-heading.Y,heading.X);
                for(int j=0;j<2;j++)
                {
                    var view=target+heading*3.45f+side*(j==0?-2.1f:2.1f);
                    p.Position=L(view,G(view)+1.78f);
                    p.Cam.Fov=65f;p.Cam.LookAt(pos-Vector3.Up*.32f);
                    await Frames(4);
                    using var im=Game.GetViewport().GetTexture().GetImage(); im.SavePng($"/downloads/b108-dusk-{i}-{j}.png");
                }
            }
        }
        GD.Print($"OWSLAMPDONE pass={passes} fail={fails}");GetTree().Quit(fails==0?0:1);
    }
}
