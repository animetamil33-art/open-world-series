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
        // the city keeps its buildings and streets alive out to 1041 m, so a 600 m far plane was clipping everything past
        // it: a distant building crossed that boundary and popped in and out of the sky as he walked
        Cam = new Camera3D { Name = "PlayerCam", Fov = BaseFov, Near = 0.2f, Far = 1100f, Current = false };
        Cam.CullMask=1; // Head/hair are layer2, never drawn inside our own camera.
        AddChild(Cam);
        // b136: the axe and the pickaxe in his hand are his own models, replacing the modelled tools entirely.
        AxeView=new Node3D{Name="AxeView",Visible=false};Cam.AddChild(AxeView);
        _axeModel=HoldTool(AxeView,"axe",new Vector3(0.30f,-0.34f,-0.66f),-0.20f,180f,out var ai,out var ap);AxeModelInfo=ai;AxePlayer=ap;_axeRest=_axeModel.Transform;
        PickView=new Node3D{Name="PickView",Visible=false};Cam.AddChild(PickView);
        // his pickaxe head is a spike at each end, so it is the same held either way round and is left unturned
        _pickModel=HoldTool(PickView,"pickaxe",new Vector3(0.26f,-0.26f,-0.60f),-0.26f,0f,out var pi,out var pp);PickModelInfo=pi;PickPlayer=pp;_pickRest=_pickModel.Transform;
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
    // ---- b136: his tools, held in the hand and swung by their own animations ----
    public Node3D AxeView, PickView;
    Node3D _axeModel, _pickModel;
    Transform3D _axeRest, _pickRest;
    public HeroModels.Info AxeModelInfo { get; private set; }
    public HeroModels.Info PickModelInfo { get; private set; }
    public AnimationPlayer AxePlayer { get; private set; }
    public AnimationPlayer PickPlayer { get; private set; }
    float _swingT = -1f;
    public const float SwingTime = 0.5f;
    public bool Swinging => _swingT >= 0f;
    public float SwingProgress => _swingT < 0f ? 0f : Mathf.Clamp(_swingT / SwingTime, 0f, 1f);

    /// <summary>Hold one of his models in the hand. The grip sits at the bottom of the frame and the model's own
    /// Chop or Mine animation rotates it from there; the view scale keeps it the size a tool reads in first person.</summary>
    static Node3D HoldTool(Node3D view, string file, Vector3 viewPos, float gripDrop, float faceY, out HeroModels.Info info, out AnimationPlayer player)
    {
        view.Position = viewPos;
        view.RotationDegrees = new Vector3(8f, -14f, -18f);
        view.Scale = Vector3.One * ToolViewScale;
        var grip = new Node3D { Name = "Grip", Position = new Vector3(0, gripDrop, 0) };
        view.AddChild(grip);
        // b136a: his axe models the blade on +Z, which is back towards the player in camera space, so the tool is
        // turned about Y to put the cutting edge forward. The turn sits on its own node so the model's own swing
        // animation keeps animating the model underneath it.
        var facing = new Node3D { Name = "Facing", RotationDegrees = new Vector3(0, faceY, 0) };
        grip.AddChild(facing);
        var model = HeroModels.Spawn(facing, file, out info, overWorld: true);
        player = info.Anim;
        float longest = Mathf.Max(info.Size.X, Mathf.Max(info.Size.Y, info.Size.Z));
        GD.Print($"OWSHERO TOOL file={file} native={longest:F2}m viewScale={ToolViewScale:F2} inHand={longest * ToolViewScale:F2}m anims=[{string.Join(",", info.Animations)}]");
        return model;
    }

    public const float ToolViewScale = 0.42f;

    public void SwingAxe()
    {
        if ((AxeView?.Visible ?? false) || (PickView?.Visible ?? false)) _swingT = 0f;
    }

    /// <summary>The swing is his model's own Chop or Mine animation, seeked from the swing timer, so the hit and the
    /// pose can never drift apart and a frame caught mid-swing shows a real pose.</summary>
    public void UpdateAxe(float dt)
    {
        if (_swingT < 0f) return;
        _swingT += dt;
        if (_swingT >= SwingTime) { _swingT = -1f; RestTools(); return; }
        float p = SwingProgress;
        if ((AxeView?.Visible ?? false) && _axeModel != null)
            HeroModels.Seek(AxePlayer, "Chop", p * AnimLength(AxePlayer, "Chop"));
        if ((PickView?.Visible ?? false) && _pickModel != null)
            HeroModels.Seek(PickPlayer, "Mine", p * AnimLength(PickPlayer, "Mine"));
    }

    /// <summary>Drive the swing to an exact point of the animation, for the frames that have to show it.</summary>
    public void PoseSwing(float progress)
    {
        _swingT = Mathf.Clamp(progress, 0f, 1f) * SwingTime;
        float p = SwingProgress;
        if ((AxeView?.Visible ?? false) && _axeModel != null)
            HeroModels.Seek(AxePlayer, "Chop", p * AnimLength(AxePlayer, "Chop"));
        if ((PickView?.Visible ?? false) && _pickModel != null)
            HeroModels.Seek(PickPlayer, "Mine", p * AnimLength(PickPlayer, "Mine"));
    }

    static float AnimLength(AnimationPlayer p, string name) =>
        p != null && p.HasAnimation(name) ? (float)p.GetAnimation(name).Length : 0f;

    void RestTools()
    {
        if (_axeModel != null) _axeModel.Transform = _axeRest;
        if (_pickModel != null) _pickModel.Transform = _pickRest;
        AxePlayer?.Stop();
        PickPlayer?.Stop();
    }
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
        // his city ends 20 m inside the 1,200 m half-span: he simply cannot walk past it
        float lim = MapImport.Active ? CityWorld.PlayLimit
            : (WorldSeedManager.GeneratorVersion>=7?1e9f:WorldSeedManager.GeneratorVersion>=6?WorldSettings.Gen6PlayLimit:WorldSettings.FarPlayLimit);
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
        // The city is pavements and kerbs, not a procedural hillside: the steepness limit refused every kerb edge
        // and read to him as an invisible wall 2 to 4 m short of a shop counter. Solid buildings, stalls, poles,
        // trees and vehicles are what stop him in the city, so the terrain gradient rule is not applied there.
        var limited = MapImport.Active ? new Vector2(nx, nz)
            : TerrainWalk.Limit(new Vector2(Position.X,Position.Z),new Vector2(nx,nz),GroundHeight);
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

        // A low step in front of him: the pavement kerb and a shopfront step are under half a metre, and the
        // capsule sits 0.13 m off the ground, so without this the ground collider stops him dead at every kerb and
        // he can never reach a counter or a tea stall. Lift the sweep to the higher ground before it tests the move.
        if (!swimming && Grounded)
        {
            // The walking height is a smoothed height field, but the ground he actually collides with is a coarse
            // height-map collider, and on a pavement the two disagree by up to half a metre: his feet were below the
            // collider surface, so its edge stopped him dead 2 to 4 m short of every counter. Ask the collider itself
            // where its surface is under the next step and lift him onto it when it is a step he could take.
            _liftTo = float.NegativeInfinity;
            var space = GetWorld3D()?.DirectSpaceState;
            if (space != null)
            {
                var from = new Vector3(nx, Position.Y + 1.2f, nz);
                var to = new Vector3(nx, Position.Y - 0.30f, nz);
                var hit = space.IntersectRay(new PhysicsRayQueryParameters3D
                {
                    From = from, To = to, CollisionMask = 1, CollideWithBodies = true,
                    Exclude = new Godot.Collections.Array<Rid> { GetRid() },
                });
                if (hit.Count > 0)
                {
                    float surface = hit["position"].AsVector3().Y + WorldSettings.EyeHeight;
                    float rise = surface - ny;
                    if (rise > 0.02f && rise < 0.75f) { ny = surface; _liftTo = surface; }
                }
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
        // never let the walking height sink below the surface he just stepped up onto, or the next frame would put
        // his feet back inside the collider and block him again
        if (_liftTo > float.NegativeInfinity) gy = Mathf.Max(gy, _liftTo);
        if (!swimming && (Grounded || Position.Y < gy))
        {
            if (!Grounded) { Grounded = true; VelY = 0f; }
            // follow the ground smoothly: a big difference is a real drop or a landing and snaps, the small
            // per-frame changes that read as invisible stairs are eased out
            float y = Mathf.Abs(gy - Position.Y) > 0.8f
                ? gy
                : Mathf.Lerp(Position.Y, gy, 1f - Mathf.Exp(-dt / 0.06f));
            Position = new Vector3(Position.X, y, Position.Z);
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

    /// <summary>His height bake is 8-bit over 180 m, so one grey level is 0.71 m: sampled raw, the ground comes
    /// out in terraces and the camera steps up and down them. A five-tap average over 0.6 m turns those steps into
    /// a slope, and the frame-to-frame filter below keeps the camera from jumping when the slope changes.</summary>
    public static float SmoothMapHeight(float x, float z)
    {
        // the bake is 16-bit now, so this only takes the hard edge off a step: a 1.5 m average, not the 3 m one
        // that was hiding the old 0.71 m grey terraces
        const float r = 1.5f;
        float sum = MapImport.HeightAt(x, z) * 4f;
        sum += MapImport.HeightAt(x + r, z) + MapImport.HeightAt(x - r, z)
             + MapImport.HeightAt(x, z + r) + MapImport.HeightAt(x, z - r);
        sum += MapImport.HeightAt(x + r, z + r) + MapImport.HeightAt(x - r, z - r)
             + MapImport.HeightAt(x + r, z - r) + MapImport.HeightAt(x - r, z + r);
        return sum / 12f;
    }

    private float _fovOff;
    /// <summary>The collider surface the last step was lifted onto, so the ground follow does not drop him back
    /// inside it. Negative infinity when no lift was needed.</summary>
    private float _liftTo = float.NegativeInfinity;

    /// <summary>Nearest living tree within reach that the player is looking at (JS rule).</summary>
    public Vector3 LastHitPos;
    /// <summary>Terrain height, or a stair/upper-floor surface the player can step onto.</summary>
    public float GroundHeight(float x, float z)
    {
        // the city build stands on his own map. Without this the player walks on the procedural height field
        // while the city is drawn somewhere else, which is how he ended up under a tree at the waterline.
        float t = MapImport.Active ? SmoothMapHeight(x, z)
            : (WorldSeedManager.GeneratorVersion >= 10 ? Gen10Terrain.Height(x, z) : TerrainNoise.HeightAtFar(x, z));
        var main = GetParent() as Main;
        if (!MapImport.Active && WorldSeedManager.GeneratorVersion >= 10 && main?.Structs != null
            && main.Structs.FordSurface(x, z, out float ford) && Position.Y >= ford + 0.2f)
            t = Mathf.Max(t, ford);
        // the street he walks on: the same band heights the street mesh is built from, so the kerb is a step
        // under his feet rather than something he sinks into
        if (MapImport.Active && StreetBuilder.Active)
        {
            float sy = StreetBuilder.SurfaceY(x, z);
            if (sy > t) t = sy;
        }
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
