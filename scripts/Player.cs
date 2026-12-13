using Godot;

namespace OpenWorldSeries;

/// <summary>
/// First-person player: position, yaw/pitch, joystick movement, drag look.
/// Phase 7 adds jump/gravity, landing impact, push-able props and the camera
/// animation layer (head bob, strafe lean, FOV push, action kicks, shake).
/// </summary>
public partial class Player : CharacterBody3D
{
    public Camera3D Cam;
    public ExplorerModel Body;
    public float Yaw;
    public float Pitch;
    public float MoveX, MoveY; // joystick -1..1
    public float Sens = 1.0f;
    public bool Invert;
    public bool SolidContact { get; private set; }

    public float X => Position.X;
    public float Z => Position.Z;

    // ---- physics ----
    public const float Gravity = 22f;
    // generator 10 water: the eye floats this far above the surface while swimming, rises at SwimRise m/s,
    // and the player moves at SwimSpeed of the land speed
    public const float SwimEye = 0.42f, SwimRise = 3.4f, SwimSpeed = 0.6f;
    const float WadeOnset = 0.12f, SwimEnter = 1.30f, SwimExit = 1.12f;
    bool _wasSwimming;
    public const float JumpSpeed = 8.2f;
    public const float BaseFov = 68f;
    public bool Flying,FlyDown,FlyUp;
    public float VelY;
    public bool Grounded = true;
    public bool WantsJump;       // latched by the JUMP button, consumed in _Process
    public float Speed;          // horizontal speed in m/s (smoothing-safe, clamped)
    public event System.Action<float> Landed;

    // ---- camera animation state ----
    // Offsets are applied as deltas on top of whatever the camera currently has, so
    // the test/screenshot harness (which moves Cam.Position and Cam.Fov itself) still works.
    private Vector3 _appliedPos;
    private float _bobT, _bobAmt, _landDip, _kickPitch, _kickRoll, _trauma, _lean;

    public override void _Ready()
    {
        CollisionLayer = 4; CollisionMask = 1 | 2;   // player layer; collide with static world and physics props (not the terrain heightfield)
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.28f, Height = 1.65f },
            Position = new Vector3(0, -0.7f, 0),
        });
        Cam = new Camera3D { Name = "PlayerCam", Fov = BaseFov, Near = 0.1f, Far = 600f, Current = false };
        Cam.CullMask=1; // Head/hair are layer2, never drawn inside our own camera.
        AddChild(Cam);
        AxeView=new Node3D{Name="AxeView",Position=new Vector3(0.3f,-0.3f,-0.7f),Visible=false,Scale=Vector3.One*0.6f};
        BuildAxe(AxeView);
        AxeView.RotationDegrees=new Vector3(8,-14,-18);Cam.AddChild(AxeView);
        PickView=new Node3D{Name="PickView",Position=new Vector3(0.3f,-0.3f,-0.7f),Visible=false,Scale=Vector3.One*0.6f};BuildPick(PickView);PickView.RotationDegrees=new Vector3(8,-14,-18);Cam.AddChild(PickView);
        Body=new ExplorerModel{Name="ExplorerBody",Position=new Vector3(0,-WorldSettings.EyeHeight,0f),FirstPerson=true};AddChild(Body);
        Position = WorldSpawnManager.SpawnPoint;
        Yaw = WorldSpawnManager.SpawnYaw;
    }

    public void Look(float dx, float dy)
    {
        float lf = 0.0042f * Sens;
        Yaw -= dx * lf;
        Pitch -= dy * lf * (Invert ? -1f : 1f);
        Pitch = Mathf.Clamp(Pitch, -1.35f, 1.35f);
    }

    /// <summary>Camera kick: a quick pitch/roll jolt that springs back, plus optional shake.</summary>
    static MeshInstance3D AxeSolid(Mesh m,Color c,Vector3 pos,Vector3? rot=null,Vector3? scale=null){var mi=AxePart(m,c,pos);if(rot.HasValue)mi.RotationDegrees=rot.Value;if(scale.HasValue)mi.Scale=scale.Value;return mi;}
    static void BuildAxe(Node3D root)
    {
        // Smooth hand axe: round tapered handle, leather grip with rounded ends, capsule collar, domed poll, lens-shaped blade with a rounded outline.
        var wood=new Color("a06f3c");var leather=new Color("4a2f1c");var iron=new Color("59616b");
        root.AddChild(AxeSolid(new CylinderMesh{TopRadius=0.02f,BottomRadius=0.026f,Height=0.70f,RadialSegments=28},wood,new Vector3(0,0.0f,0)));
        root.AddChild(AxeSolid(new CapsuleMesh{Radius=0.031f,Height=0.26f,RadialSegments=24,Rings=8},leather,new Vector3(0,-0.2f,0)));
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=24,Rings=12},leather,new Vector3(0,-0.345f,0),null,new Vector3(0.038f,0.03f,0.038f)));
        root.AddChild(AxeSolid(new CapsuleMesh{Radius=0.036f,Height=0.115f,RadialSegments=24,Rings=8},iron,new Vector3(0,0.27f,0)));
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=24,Rings=12},new Color("464d55"),new Vector3(0.048f,0.27f,0),null,new Vector3(0.034f,0.05f,0.03f)));
        var bl=AxePart(BladeMesh(),Colors.White,new Vector3(-0.03f,0.27f,0),0.3f,0.35f);bl.Scale=new Vector3(0.9f,0.9f,1f);root.AddChild(bl);
    }
    static void BuildPick(Node3D root)
    {
        // Smooth pickaxe: round handle and grip, steel collar, and a curved double-ended head made of tapering rounded segments.
        var wood=new Color("a06f3c");var leather=new Color("4a2f1c");
        root.AddChild(AxeSolid(new CylinderMesh{TopRadius=0.02f,BottomRadius=0.026f,Height=0.74f,RadialSegments=28},wood,new Vector3(0,0.0f,0)));
        root.AddChild(AxeSolid(new CapsuleMesh{Radius=0.031f,Height=0.26f,RadialSegments=24,Rings=8},leather,new Vector3(0,-0.2f,0)));
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=24,Rings=12},leather,new Vector3(0,-0.365f,0),null,new Vector3(0.038f,0.03f,0.038f)));
        var head=AxePart(PickHeadMesh(),Colors.White,new Vector3(0,0,0),0.4f,0.2f);root.AddChild(head);
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=24,Rings=12},new Color("7b8590"),new Vector3(0,0.37f,0),null,new Vector3(0.05f,0.05f,0.045f)));
    }
    public Node3D PickView;
    /// <summary>One smooth curved head: a tube swept along an arc, thick in the middle and tapering to rounded points at both ends.</summary>
    static ArrayMesh PickHeadMesh()
    {
        const int Steps=28,Sides=14;var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 C(float t)=>new Vector3(0.27f*t,0.37f-0.085f*t*t,0);
        Vector3 Pt(int i,int k,out Color col)
        {
            float t=-1f+2f*i/Steps;float taper=Mathf.Pow(Mathf.Max(0,1f-Mathf.Pow(Mathf.Abs(t),2.2f)),0.55f);float r=0.006f+0.032f*taper;
            float dt=0.001f;var tan=(C(t+dt)-C(t-dt)).Normalized();var n1=new Vector3(-tan.Y,tan.X,0);var n2=Vector3.Back;
            float a=k*Mathf.Tau/Sides;var o=n1*Mathf.Cos(a)*r*1.0f+n2*Mathf.Sin(a)*r*0.9f;
            float shade=0.62f+0.3f*(Mathf.Cos(a)*0.5f+0.5f)*(1f-0.3f*Mathf.Abs(t));col=new Color(shade*0.93f,shade*0.97f,shade);
            return C(t)+o;
        }
        for(int i=0;i<Steps;i++)for(int k=0;k<Sides;k++)
        {
            var a=Pt(i,k,out var ca);var b=Pt(i,k+1,out var cb);var c=Pt(i+1,k,out var cc);var d=Pt(i+1,k+1,out var cd);
            st.SetColor(ca);st.AddVertex(a);st.SetColor(cb);st.AddVertex(b);st.SetColor(cc);st.AddVertex(c);
            st.SetColor(cb);st.AddVertex(b);st.SetColor(cd);st.AddVertex(d);st.SetColor(cc);st.AddVertex(c);
        }
        st.GenerateNormals();return st.Commit();
    }
    static Vector2 Cr(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float t){float t2=t*t,t3=t2*t;return 0.5f*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*t2+(-a+3*b-3*c+d)*t3);}
    static ArrayMesh BladeMesh()
    {
        var ctrl=new[]{new Vector2(0,0.045f),new Vector2(-0.06f,0.05f),new Vector2(-0.12f,0.085f),new Vector2(-0.18f,0.15f),new Vector2(-0.225f,0.15f),new Vector2(-0.238f,0.07f),new Vector2(-0.24f,0),new Vector2(-0.238f,-0.07f),new Vector2(-0.225f,-0.15f),new Vector2(-0.18f,-0.15f),new Vector2(-0.12f,-0.085f),new Vector2(-0.06f,-0.05f),new Vector2(0,-0.045f),new Vector2(0.012f,0)};
        int n=ctrl.Length;var outline=new System.Collections.Generic.List<Vector2>();
        for(int k=0;k<n;k++){var a=ctrl[(k+n-1)%n];var b=ctrl[k];var c=ctrl[(k+1)%n];var d=ctrl[(k+2)%n];for(int sdiv=0;sdiv<8;sdiv++)outline.Add(Cr(a,b,c,d,sdiv/8f));}
        int m=outline.Count;var centre=new Vector2(-0.14f,0);const int Rings=7;
        var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 P(int ring,int idx,int face){float sc=1f-ring/(float)Rings;var o=outline[idx%m];var v=centre+(o-centre)*sc;float taper=Mathf.Clamp(1f-(-v.X)/0.25f,0.12f,1f);float th=0.02f*taper*Mathf.Sqrt(Mathf.Max(0,1f-sc*sc))*(1f-0.12f*sc);return new Vector3(v.X,v.Y,face*th);}
        Color C(int ring){float sc=1f-ring/(float)Rings;return new Color("b3bec9").Lerp(new Color("ffffff"),Mathf.Pow(sc,4f));}
        Vector3 N(int ring,int idx,int face){float sc=1f-ring/(float)Rings;var o=outline[idx%m];var rad=(o-centre).Normalized();float rim=Mathf.Pow(sc,3f);var nrm=new Vector3(rad.X*rim*0.9f,rad.Y*rim*0.9f,face*(1f-0.7f*rim));return nrm.Normalized();}
        for(int face=-1;face<=1;face+=2)
        {
            for(int r=0;r<Rings;r++)for(int i=0;i<m;i++)
            {
                int i2=i+1;
                Vector3 a=P(r,i,face),b=P(r,i2,face),c=P(r+1,i,face),d=P(r+1,i2,face);
                void V(Vector3 pt,int rr,int ii){st.SetColor(C(rr));st.SetNormal(N(rr,ii,face));st.AddVertex(pt);}
                if(face<0){V(a,r,i);V(b,r,i2);V(c,r+1,i);V(b,r,i2);V(d,r+1,i2);V(c,r+1,i);}
                else{V(a,r,i);V(c,r+1,i);V(b,r,i2);V(b,r,i2);V(c,r+1,i);V(d,r+1,i2);}
            }
        }
        return st.Commit();
    }
    public Node3D AxeView;float _swingT=-1f;const float SwingTime=0.3f;
    static MeshInstance3D AxePart(Mesh m,Color c,Vector3 pos,float rough=0.6f,float metal=0f)=>new MeshInstance3D{Mesh=m,Position=pos,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,MaterialOverride=new StandardMaterial3D{AlbedoColor=c,VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled,Roughness=rough,Metallic=metal,EmissionEnabled=true,Emission=c*0.3f,NoDepthTest=true,RenderPriority=10}};
    public void SwingAxe(){if((AxeView!=null&&AxeView.Visible)||(PickView!=null&&PickView.Visible))_swingT=0f;}
    public void UpdateAxe(float dt){if(AxeView==null)return;float k=0;if(_swingT>=0){_swingT+=dt;if(_swingT>=SwingTime)_swingT=-1f;else k=Mathf.Sin(_swingT/SwingTime*Mathf.Pi);}foreach(var v in new[]{AxeView,PickView}){if(v==null)continue;v.RotationDegrees=new Vector3(8-70*k,-14+10*k,-18-8*k);v.Position=new Vector3(0.3f-0.08f*k,-0.3f+0.04f*k,-0.7f-0.1f*k);}}
    public void Kick(float pitch, float roll = 0f, float shake = 0f)
    {
        _kickPitch += pitch;
        _kickRoll += roll;
        _trauma = Mathf.Min(1f, _trauma + shake);
    }

    public void AddTrauma(float t) => _trauma = Mathf.Min(1f, _trauma + t);

    // Inland water uses the same shoreline test as its mesh; the sea is a separate plane.
    public bool WaterAt(float x, float z, float eye, out float level, out float depth)
    {
        level = WorldSettings.WaterY;
        depth = 0f;
        if (WorldSeedManager.GeneratorVersion < 10) return false;
        if (Gen10Terrain.Wet(x, z, out double river, out _) && river > level) level = (float)river;
        if ((GetParent() as Main)?.Structs?.FordSurface(x,z,out float deck) == true && eye >= deck + 0.2f)
            return false;
        depth = level - GroundHeight(x,z);
        return depth > 0.03f;
    }

    float _wadeDistance;
    bool _wadeActive, _wadeLeft;
    public int WadeStepCount { get; private set; }
    public Vector3 LastWadeStep { get; private set; }

    void ResetWade() { _wadeActive = false; _wadeDistance = 0f; }
    void WadeStep(Vector3 from, Main main)
    {
        Vector2 step = new(Position.X-from.X,Position.Z-from.Z);
        if (WorldSeedManager.GeneratorVersion<10 || !Grounded || _wasSwimming || Speed<0.2f || step.LengthSquared()<0.000001f
            || !WaterAt(Position.X,Position.Z,Position.Y,out float level,out float depth) || depth<0.10f || depth>1.20f)
        { ResetWade(); return; }
        if (!_wadeActive) { _wadeActive = true; _wadeDistance = 0.45f; }
        _wadeDistance += step.Length();
        if (_wadeDistance < 0.80f) return;
        _wadeDistance = Mathf.Min(0.23f,_wadeDistance-0.80f);
        _wadeLeft = !_wadeLeft;
        var dir=step.Normalized();
        var offset=dir*0.13f+new Vector2(-dir.Y,dir.X)*(_wadeLeft?-0.14f:0.14f);
        var pos=new Vector3(Position.X+offset.X,level,Position.Z+offset.Y);
        if (!WaterAt(pos.X,pos.Z,Position.Y,out float footLevel,out _)) { pos.X=Position.X; pos.Z=Position.Z; }
        else pos.Y=footLevel;
        WadeStepCount++;
        LastWadeStep=pos;
        Fx.Ripple(main,pos+Vector3.Up*0.035f,0.52f,0.54f,0.24f);
        Fx.Burst(main,pos+Vector3.Up*0.04f,new Color("d7f4f9"),7,1.75f,0.043f,0.36f,Vector3.Up,59f,-8f);
    }

    public override void _Process(double delta)
    {
        UpdateAxe((float)delta);
        SolidContact = false;
        if (GetParent() is Main main && (main.WaitingForSpawnTerrain || main.State != GameState.Game || main.Ui.PauseRoot.Visible || main.Ui.SettingsRoot.Visible || main.Ui.GameExitDlg.Visible || main.Ui.BackpackRoot.Visible))
        { MoveX = MoveY = 0; WantsJump = false; ResetWade(); return; }
        float dt = (float)delta;
        Body.Animate(dt,Speed,Grounded,true);
        float kx = MoveX, ky = MoveY;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) ky -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) ky += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) kx -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) kx += 1;
        float kl = Mathf.Sqrt(kx * kx + ky * ky);
        if (kl > 1f) { kx /= kl; ky /= kl; }

        Vector3 p0 = Position;
        float sinY = Mathf.Sin(Yaw), cosY = Mathf.Cos(Yaw);
        float fwdX = -sinY, fwdZ = -cosY;
        float rightX = cosY, rightZ = -sinY;
        float nx = Position.X + (fwdX * -ky + rightX * kx) * WorldSettings.MoveSpeed * dt;
        float nz = Position.Z + (fwdZ * -ky + rightZ * kx) * WorldSettings.MoveSpeed * dt;
        float lim = WorldSeedManager.GeneratorVersion>=7?1e9f:WorldSeedManager.GeneratorVersion>=6?WorldSettings.Gen6PlayLimit:WorldSettings.FarPlayLimit;
        nx = Mathf.Clamp(nx, -lim, lim);
        nz = Mathf.Clamp(nz, -lim, lim);

        if(Flying && GetParent() is Main owner && owner.Creative)
        {
            float up=(FlyUp||WantsJump||Input.IsKeyPressed(Key.Space))?1:0;
            float down=(FlyDown||Input.IsKeyPressed(Key.Shift))?1:0;
            WantsJump=false;VelY=0;Grounded=false;_wasSwimming=false;ResetWade();
            float y=Mathf.Clamp(Position.Y+(up-down)*WorldSettings.MoveSpeed*dt,TerrainNoise.HeightAtFar(nx,nz)+WorldSettings.EyeHeight,2200);
            var hit=MoveAndCollide(new Vector3(nx,y,nz)-Position);SolidContact=hit!=null;
            Speed=new Vector2(Position.X-p0.X,Position.Z-p0.Z).Length()/Mathf.Max(dt,.0001f);Rotation=new Vector3(0,Yaw,0);AnimateCamera(dt,kx);return;
        }
        var limited=TerrainWalk.Limit(new Vector2(Position.X,Position.Z),new Vector2(nx,nz),GroundHeight);
        nx=limited.X;nz=limited.Y;
        bool wet = WaterAt(nx,nz,Position.Y,out float level,out float depth);
        if (wet && depth > WadeOnset && Position.Y-WorldSettings.EyeHeight < level+0.12f)
        {
            float t = Mathf.Clamp((depth-WadeOnset)/(SwimEnter-WadeOnset),0,1);
            float pace = Mathf.Lerp(1f,SwimSpeed,t*t*(3f-2f*t));
            nx = Mathf.Lerp(Position.X,nx,pace);
            nz = Mathf.Lerp(Position.Z,nz,pace);
            wet = WaterAt(nx,nz,Position.Y,out level,out depth);
        }
        float gyNew = GroundHeight(nx, nz) + WorldSettings.EyeHeight;
        bool jump = WantsJump || Input.IsKeyPressed(Key.Space);
        WantsJump = false;
        if (jump && Grounded)
        {
            VelY = JumpSpeed;
            Grounded = false;
            _landDip += 0.07f;
        }
        if (Grounded && Position.Y - gyNew > 0.9f) { Grounded = false; VelY = 0f; }

        float ny;
        bool landedNow = false;
        float impact = 0f;
        // Use actual water depth, not the last frame's foot position, with hysteresis at the edge.
        // The bed-following floor prevents sinking beneath the shallow part while exiting a swim.
        bool swimming = wet && depth >= (_wasSwimming ? SwimExit : SwimEnter)
            && (_wasSwimming || Position.Y - WorldSettings.EyeHeight < level - 0.10f);
        bool fromSwim = _wasSwimming;
        _wasSwimming = swimming;
        if (swimming)
        {
            VelY = 0f;
            Grounded = false;
            ny = Mathf.Max(gyNew, Mathf.MoveToward(Position.Y, level + SwimEye, SwimRise * dt));
            // A spawn/reload already below the surface catches up without momentarily using the bed as a floor.
            if (Position.Y < level + 0.1f) ny = Mathf.Max(ny, level + 0.1f);
        }
        else if (Grounded)
        {
            ny = gyNew;
            VelY = 0f;
        }
        else
        {
            VelY -= Gravity * dt;
            ny = Position.Y + VelY * dt;
            if (ny <= gyNew)
            {
                impact = -VelY;
                ny = gyNew;
                Grounded = true;
                VelY = 0f;
                landedNow = !fromSwim && impact > 0.5f;
            }
        }

        // Sweep the first-person body through solid trunks/rocks and push loose props.
        // A swept capsule avoids tunnelling on slow frames; slide the remainder
        // instead of snapping the camera.
        Vector3 motion = new Vector3(nx, ny, nz) - Position;
        for (int slide = 0; slide < 3 && motion.LengthSquared() > 0.0000001f; slide++)
        {
            var hit = MoveAndCollide(motion);
            if (hit == null) break;
            SolidContact = true;
            if (hit.GetCollider() is RigidBody3D rb)
            {
                Vector3 n = hit.GetNormal();
                Vector3 push = new Vector3(-n.X, 0f, -n.Z);
                if (push.LengthSquared() > 0.0001f)
                    rb.ApplyCentralImpulse(push.Normalized() * rb.Mass * Mathf.Clamp(Speed * 0.05f + 0.15f, 0.15f, 0.5f));
            }
            motion = hit.GetRemainder().Slide(hit.GetNormal());
        }

        float gy = GroundHeight(Position.X, Position.Z) + WorldSettings.EyeHeight;
        if (!swimming && (Grounded || Position.Y < gy))
        {
            if (!Grounded) { Grounded = true; VelY = 0f; }
            Position = new Vector3(Position.X, gy, Position.Z);
        }
        Rotation = new Vector3(0, Yaw, 0);

        Speed = Mathf.Min(new Vector2(Position.X - p0.X, Position.Z - p0.Z).Length() / Mathf.Max(dt, 0.0001f), WorldSettings.MoveSpeed * 1.3f);

        if (GetParent() is Main wadeMain) WadeStep(p0,wadeMain);

        if (landedNow)
        {
            _landDip += Mathf.Clamp(impact * 0.018f, 0.04f, 0.3f);
            _kickPitch -= Mathf.Clamp(impact * 0.004f, 0.01f, 0.07f);
            AddTrauma(Mathf.Clamp(impact * 0.03f, 0f, 0.45f));
            Landed?.Invoke(impact);
        }

        AnimateCamera(dt, kx);
    }

    private void AnimateCamera(float dt, float strafe)
    {
        // head bob: only while walking on the ground, fades out in the air
        float want = Grounded ? Mathf.Clamp(Speed / WorldSettings.MoveSpeed, 0f, 1f) : 0f;
        _bobAmt = Anim.Damp(_bobAmt, want, 10f, dt);
        _bobT += dt * (5f + Speed * 0.8f);
        float bobX = Mathf.Sin(_bobT) * 0.03f * _bobAmt;
        float bobY = Mathf.Abs(Mathf.Sin(_bobT)) * 0.05f * _bobAmt - 0.025f * _bobAmt;

        // spring-back for the one-shot offsets
        _landDip = Anim.Damp(_landDip, 0f, 9f, dt);
        _kickPitch = Anim.Damp(_kickPitch, 0f, 12f, dt);
        _kickRoll = Anim.Damp(_kickRoll, 0f, 12f, dt);
        _lean = Anim.Damp(_lean, -strafe * 0.016f, 8f, dt);
        _trauma = Mathf.Max(0f, _trauma - dt * 1.8f);

        float sh = _trauma * _trauma;
        float shx = (GD.Randf() * 2f - 1f) * 0.03f * sh;
        float shy = (GD.Randf() * 2f - 1f) * 0.03f * sh;
        float shz = (GD.Randf() * 2f - 1f) * 0.04f * sh;

        Cam.Rotation = new Vector3(Pitch + _kickPitch + shx, shy, _kickRoll + _lean + shz + Mathf.Sin(_bobT) * 0.005f * _bobAmt);

        Vector3 pos = new Vector3(bobX, bobY - _landDip, 0f);
        Cam.Position += pos - _appliedPos;
        _appliedPos = pos;

        // FOV push: wider while moving fast or airborne (applied as a delta, see above)
        float fovOff = Speed * 0.3f + (Grounded ? 0f : 2.5f);
        float fovNew = Anim.Damp(_fovOff, fovOff, 6f, dt);
        Cam.Fov = Mathf.Max(5f, Cam.Fov + (fovNew - _fovOff));
        _fovOff = fovNew;
    }

    private float _fovOff;

    /// <summary>Nearest living tree within reach that the player is looking at (JS rule).</summary>
    public Vector3 LastHitPos;
    /// <summary>Terrain height, or a stair/upper-floor surface the player can step onto.</summary>
    public float GroundHeight(float x, float z)
    {
        // generator 10 digs river beds, so the player stands on the carved ground, not the old surface above it
        float t = WorldSeedManager.GeneratorVersion >= 10 ? Gen10Terrain.Height(x, z) : TerrainNoise.HeightAtFar(x, z);
        var main = GetParent() as Main;
        if (WorldSeedManager.GeneratorVersion >= 10 && main?.Structs != null
            && main.Structs.FordSurface(x, z, out float ford) && Position.Y >= ford + 0.2f)
            t = Mathf.Max(t, ford);
        var b = main?.Build;
        if (b != null && b.Count > 0 && b.Surface(x, z, Position.Y - WorldSettings.EyeHeight, out float h) && h > t) return h;
        return t;
    }
    public ResourceGenerator NearestTreeInView(System.Collections.Generic.List<ResourceGenerator> trees, float reach = WorldSettings.Reach)
    {
        // Use the same rendered center ray for the reticle and the CHOP action.
        // Physics finds the first solid obstruction. The trunk's rendered triangles
        // then reject the wider walking collider's empty corners and tapered edge.
        var origin = Cam.GlobalPosition;
        var direction = -Cam.GlobalBasis.Z.Normalized();
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * reach, 1u | 2u);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return null;
        LastHitPos = (Vector3)hit["position"];
        Node node = hit["collider"].AsGodotObject() as Node;
        while (node != null && node is not ResourceGenerator) node = node.GetParent();
        if (node is not ResourceGenerator tree || tree.Hp <= 0 || !tree.Visible) return null;
        if (tree.ImportedVisual) return tree; // the authored canopy is not a valid target; only its trunk collider is
        if (tree.Visual.GetChild(0) is not MeshInstance3D trunk) return null;
        var inverse = trunk.GlobalTransform.AffineInverse();
        var localOrigin = inverse * origin;
        var localDirection = (inverse.Basis * direction).Normalized();
        for (int surface=0;surface<trunk.Mesh.GetSurfaceCount();surface++)
        {
            var arrays=trunk.Mesh.SurfaceGetArrays(surface);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int count=indices.Length>0?indices.Length:vertices.Length;
            for(int i=0;i+2<count;i+=3)
            {
                var point=Geometry3D.RayIntersectsTriangle(localOrigin,localDirection,
                    vertices[indices.Length>0?indices[i]:i],vertices[indices.Length>0?indices[i+1]:i+1],vertices[indices.Length>0?indices[i+2]:i+2]);
                if(point.VariantType==Variant.Type.Vector3 && origin.DistanceTo(trunk.GlobalTransform*point.AsVector3())<=WorldSettings.Reach) return tree;
            }
        }
        return null;
    }
}
