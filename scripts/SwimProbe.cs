using Godot;
using System;
using System.Threading.Tasks;

namespace OpenWorldSeries;

// Drive the normal player movement across actual river and ocean edges, with no motion teleports.
public partial class SwimProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok,string what) { if(ok)pass++;else fail++;GD.Print($"OWSSWIM {(ok?"PASS":"FAIL")} {what}"); }
    async Task Frame() => await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
    async Task Settle()
    {
        var s=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
        for(int n=0;n<440;n++)
        { await Frame(); if(n>=12 && s.Settled && s.HasCompleteCoverage(new(Game.PlayerNode.X,Game.PlayerNode.Z))) return; }
        Check(false,"terrain coverage settled");
    }
    static float G(Vector2 v)=>Gen10Terrain.HeightD(v.X,v.Y);
    static float WetDepth(Vector2 v,bool sea)
        => sea ? WorldSettings.WaterY-G(v) : Gen10Terrain.WetD(v.X,v.Y) ? (float)(Gen10Terrain.Level(v.X,v.Y)-Gen10Terrain.DryBelow-Gen10Terrain.BankDrop)-G(v) : -1f;
    static Vector2 FindBank(bool sea,out Vector2 inland,out Vector2 direction)
    {
        if (!sea)
        {
            inland=new Vector2(-3010.222f,787.2218f); direction=new Vector2(-0.70710677f,0.70710677f);
            return new Vector2(-3018f,795f);
        }
        // Verified seed-7 coast: use the same radial profile measured by CoastProbe.
        var shore=new Vector2(-994f,-3709f);
        direction=shore.Normalized();
        inland=shore-direction*22f;
        return shore+direction*28f;
    }
    public override async void _Ready()
    {
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        Game.CurrentWorld.clockRunning=false; Game.GameMinutes=790;
        var p=Game.PlayerNode;
        bool sea=Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsseaedge")>=0;
        bool wadePhoto=Array.IndexOf(OS.GetCmdlineUserArgs(),"--owswadephoto")>=0;
        bool before=Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsedgebefore")>=0;
        bool render=DisplayServer.GetName()!="headless";
        var spot=FindBank(sea,out var dry,out var d);
        GD.Print($"OWSEDGE terrain={(sea?"sea":"river")} start={dry} deep={spot} dir={d} depth={WetDepth(spot,sea):F2}");
        if(d==Vector2.Zero || WetDepth(spot,sea)<1.34f || WetDepth(dry,sea)>0f){ Check(false,"a dry-to-deep line was found"); GetTree().Quit(1);return; }
        Vector3 Local(Vector2 v,float y)=>new(v.X-(float)WorldOrigin.X,y,v.Y-(float)WorldOrigin.Z);
        Vector2 Now()=>new(p.X+(float)WorldOrigin.X,p.Z+(float)WorldOrigin.Z);
        float Level(Vector2 v)=>sea?WorldSettings.WaterY:(float)(Gen10Terrain.Level(v.X,v.Y)-Gen10Terrain.DryBelow-Gen10Terrain.BankDrop);
        float Yaw(Vector2 v)=>Mathf.Atan2(-v.X,-v.Y);
        p.SetProcess(false);
        float br=0;
        while(br<dry.DistanceTo(spot) && WetDepth(dry+d*br,sea)<=0.02f)br+=0.25f;
        var side=new Vector2(-d.Y,d.X);
        var view=dry+d*(br-5.5f)-side*2.6f;
        if(WetDepth(view,sea)>0) view=dry;
        p.Position=Local(view,G(view)+2.5f);
        if(render) await Settle();
        GD.Print($"OWSEDGE cameraAt={view} signedWaterDepth={WetDepth(view,sea):F2}");
        var aim=dry+d*(br+4.2f)+side*5.2f;
        p.Cam.LookAt(Local(aim,Level(aim)+0.26f));
        for(int n=0;n<6;n++)await Frame();
        string label=sea?"sea":"river", phase=before?"before":"after";
        if(render) using(var image=Game.GetViewport().GetTexture().GetImage())image.SavePng($"/downloads/b105-{label}-land-{phase}.png");
        if (Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsedgephoto")>=0){GetTree().Quit(fail==0?0:1);return;}
        if (wadePhoto && render)
        {
            float t=br;
            while (t < dry.DistanceTo(spot) && WetDepth(dry+d*t,sea)<0.43f)t+=0.12f;
            Vector2 wade=dry+d*t;
            var cam=new Camera3D { Near=0.08f, Far=300f, Fov=58f };
            AddChild(cam);
            cam.GlobalPosition=Local(view,G(view)+1.47f);
            cam.LookAt(Local(wade,Level(wade)+0.46f)); cam.MakeCurrent();
            p.Position=Local(wade,G(wade)+WorldSettings.EyeHeight);
            p.Yaw=Yaw(d); p.Pitch=0; p.Grounded=true; p.VelY=0; p.SetProcess(true);
            for(int n=0;n<60;n++) await Frame();
            int startStep=p.WadeStepCount;
            for(int n=0;n<45 && p.WadeStepCount==startStep;n++){p.MoveY=-0.28f; await Frame();}
            p.MoveY=0;
            for(int n=0;n<8;n++) await Frame();
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b106-wading-step.png");
            Check(p.WadeStepCount>startStep && WetDepth(Now(),sea)>0.1f,"live player is in shallow water when the land-side photo captures a step");
            GetTree().Quit(fail==0?0:1);return;
        }
        p.Position=Local(dry,G(dry)+WorldSettings.EyeHeight);
        p.Yaw=Yaw(d);p.Pitch=-0.10f;p.Grounded=true;p.VelY=0;p.SetProcess(true);
        bool shallowWalk=false,deepSwim=false; float lowest=99f, shallowSpeed=0, drySpeed=0;
        int waveSteps=0, deepSteps=-1;
        bool heights=true, stillPaused=false, noDrySpray=true;
        float maxStep=0, last=p.Position.Y; int deepTicks=0;
        for(int k=0;k<950;k++)
        {
            p.MoveY=-0.78f; await Frame();
            var q=Now();float depth=WetDepth(q,sea),eye=p.Cam.GlobalPosition.Y-Level(q);
            if(p.WadeStepCount!=waveSteps)
            {
                var wp=p.LastWadeStep;
                var w=new Vector2(wp.X+(float)WorldOrigin.X,wp.Z+(float)WorldOrigin.Z);
                heights &= Mathf.Abs(wp.Y-Level(w))<0.004f && WetDepth(w,sea)>0f;
                noDrySpray &= depth>0.05f;
                waveSteps=p.WadeStepCount;
            }
            if(!stillPaused && depth>.30f && depth<.68f && p.WadeStepCount>0)
            {
                int prev=p.WadeStepCount; p.MoveY=0;
                for(int i=0;i<20;i++)await Frame();
                stillPaused=true; Check(p.WadeStepCount==prev,"stopping in shallow water does not emit any new splashes");
            }
            if(depth<-.03f && p.Grounded) drySpeed=Mathf.Max(drySpeed,p.Speed);
            if(depth>=0.43f && depth<=0.65f && p.Grounded){shallowWalk=true; shallowSpeed=Mathf.Max(shallowSpeed,p.Speed);}
            if(depth>0.10f) lowest=Mathf.Min(lowest,eye);
            maxStep=Mathf.Max(maxStep,Mathf.Abs(p.Position.Y-last)); last=p.Position.Y;
            if(depth>=1.34f){if(deepSteps<0) deepSteps=p.WadeStepCount; deepTicks++;deepSwim|=!p.Grounded; if(deepTicks>=9)break;}
            if((q-dry).Dot(d)>dry.DistanceTo(spot)+2f)break;
        }
        p.MoveY=0;
        for(int k=0;k<38;k++)await Frame();
        Check(waveSteps>=2 && heights && noDrySpray,"at least two live steps emit at the actual water surface, never on dry ground");
        Check(deepSteps>=0 && p.WadeStepCount==deepSteps,"deep swimming emits no new shallow steps");
        float eyeHold=p.Cam.GlobalPosition.Y-Level(Now()),depthHold=WetDepth(Now(),sea);
        GD.Print($"OWSEDGE hold={Now()} depth={depthHold:F2} eye={eyeHold:F2} shallowSpeed={shallowSpeed:F2} drySpeed={drySpeed:F2} minEye={lowest:F2} maxStep={maxStep:F2} grounded={p.Grounded}");
        Check(shallowWalk&&shallowSpeed<drySpeed*.98f,"walks on the shallow bed with reduced speed");
        Check(deepSwim&&!p.Grounded&&depthHold>=1.28f&&Mathf.Abs(eyeHold-Player.SwimEye)<.23f,"floats at the deep surface instead of walking underwater");
        Check(lowest>=.08f && maxStep<.50f,"water entry stays above the surface without a large height snap");
        if(render) using(var image=Game.GetViewport().GetTexture().GetImage())image.SavePng($"/downloads/b105-{label}-in-water-{phase}.png");
        p.Yaw=Yaw(-d);
        for(int k=0;k<1050;k++)
        {
            p.MoveY=-0.78f;await Frame();
            if((Now()-dry).Dot(d)<1.1f && WetDepth(Now(),sea)<-.03f && p.Grounded)break;
        }
        p.MoveY=0;
        GD.Print($"OWSEDGE exit={Now()} metreFromStart={Now().DistanceTo(dry):F2} depth={WetDepth(Now(),sea):F2} eyeGround={p.Position.Y-G(Now()):F2} grounded={p.Grounded}");
        Check(p.Grounded&&WetDepth(Now(),sea)<-.03f&&Mathf.Abs(p.Position.Y-G(Now())-WorldSettings.EyeHeight)<.11f,"walks back up the bank without jumping or teleporting");
        int dryCount=p.WadeStepCount;
        for(int n=0;n<16;n++){p.MoveY=-0.78f; await Frame();}
        p.MoveY=0;
        Check(stillPaused && p.WadeStepCount==dryCount && WetDepth(Now(),sea)<0,"after walking onto dry land the step splash stops");
        GD.Print($"OWSWADE count={p.WadeStepCount} deepOnEntry={deepSteps} dryAfterExit={dryCount}");
        GD.Print($"OWSSWIMDONE pass={pass} fail={fail}"); GetTree().Quit(fail==0?0:1);
    }
}
