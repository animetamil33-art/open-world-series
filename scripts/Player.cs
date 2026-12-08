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
        // Smooth hand axe: tapered round handle, leather grip, round pommel, steel collar, curved bevelled blade with a bright edge.
        root.AddChild(AxeSolid(new CylinderMesh{TopRadius=0.021f,BottomRadius=0.027f,Height=0.70f,RadialSegments=16},new Color("a06f3c"),new Vector3(0,0.0f,0)));
        root.AddChild(AxeSolid(new CylinderMesh{TopRadius=0.031f,BottomRadius=0.031f,Height=0.2f,RadialSegments=16},new Color("4a2f1c"),new Vector3(0,-0.2f,0)));
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=14,Rings=8},new Color("4a2f1c"),new Vector3(0,-0.36f,0),null,new Vector3(0.036f,0.03f,0.036f)));
        root.AddChild(AxeSolid(new CylinderMesh{TopRadius=0.034f,BottomRadius=0.034f,Height=0.1f,RadialSegments=16},new Color("59616b"),new Vector3(0,0.27f,0)));
        root.AddChild(AxeSolid(new SphereMesh{Radius=1,Height=2,RadialSegments=14,Rings=8},new Color("3d444c"),new Vector3(0.045f,0.27f,0),null,new Vector3(0.036f,0.055f,0.034f)));
        var bl=AxePart(BladeMesh(),Colors.White,new Vector3(-0.03f,0.27f,0));bl.Scale=new Vector3(0.82f,0.82f,1f);root.AddChild(bl);
    }
    static ArrayMesh BladeMesh()
    {
        // 2D profile in XY: leaves the collar at x=0, flares and curves out to a rounded cutting edge at x~-0.2.
        var pts=new System.Collections.Generic.List<Vector2>();
        pts.Add(new Vector2(0,0.05f));pts.Add(new Vector2(-0.06f,0.10f));pts.Add(new Vector2(-0.13f,0.14f));
        for(int i=0;i<=10;i++){float t=1f-i/5f;float ang=t*Mathf.Pi/2f;pts.Add(new Vector2(-0.15f-0.06f*Mathf.Cos(ang),0.14f*Mathf.Sin(ang)*1.0f));}
        pts.Add(new Vector2(-0.13f,-0.14f));pts.Add(new Vector2(-0.06f,-0.10f));pts.Add(new Vector2(0,-0.05f));
        var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        Color Col(Vector2 v){float k=Mathf.Clamp((-v.X-0.04f)/0.2f,0,1);return new Color("8e99a5").Lerp(new Color("f2f7fb"),k*k);}
        float Th(Vector2 v){return 0.028f*Mathf.Clamp(1f-(-v.X)/0.215f,0.04f,1f);}
        for(int face=-1;face<=1;face+=2)
        {
            // fan from the centre-left point, ordered so the winding faces outward
            var c=new Vector2(-0.07f,0);
            for(int i=0;i<pts.Count-1;i++)
            {
                var a=pts[i];var b=pts[i+1];
                Vector3 A=new Vector3(a.X,a.Y,face*Th(a)),B=new Vector3(b.X,b.Y,face*Th(b)),C=new Vector3(c.X,c.Y,face*Th(c));
                if(face>0){st.SetColor(Col(c));st.AddVertex(C);st.SetColor(Col(a));st.AddVertex(A);st.SetColor(Col(b));st.AddVertex(B);}
                else{st.SetColor(Col(c));st.AddVertex(C);st.SetColor(Col(b));st.AddVertex(B);st.SetColor(Col(a));st.AddVertex(A);}
            }
        }
        var mesh=st.Commit();return mesh;
    }
    public Node3D AxeView;float _swingT=-1f;const float SwingTime=0.3f;
    static MeshInstance3D AxePart(Mesh m,Color c,Vector3 pos)=>new MeshInstance3D{Mesh=m,Position=pos,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,MaterialOverride=new StandardMaterial3D{AlbedoColor=c,VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled,ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,NoDepthTest=true,RenderPriority=10}};
    public void SwingAxe(){if(AxeView!=null&&AxeView.Visible)_swingT=0f;}
    public void UpdateAxe(float dt){if(AxeView==null)return;float k=0;if(_swingT>=0){_swingT+=dt;if(_swingT>=SwingTime)_swingT=-1f;else k=Mathf.Sin(_swingT/SwingTime*Mathf.Pi);}AxeView.RotationDegrees=new Vector3(8-70*k,-14+10*k,-18-8*k);AxeView.Position=new Vector3(0.3f-0.08f*k,-0.3f+0.04f*k,-0.7f-0.1f*k);}
    public void Kick(float pitch, float roll = 0f, float shake = 0f)
    {
        _kickPitch += pitch;
        _kickRoll += roll;
        _trauma = Mathf.Min(1f, _trauma + shake);
    }

    public void AddTrauma(float t) => _trauma = Mathf.Min(1f, _trauma + t);

    public override void _Process(double delta)
    {
        UpdateAxe((float)delta);
        SolidContact = false;
        if (GetParent() is Main main && (main.WaitingForSpawnTerrain || main.State != GameState.Game || main.Ui.PauseRoot.Visible || main.Ui.SettingsRoot.Visible || main.Ui.GameExitDlg.Visible || main.Ui.BackpackRoot.Visible))
        { MoveX = MoveY = 0; WantsJump = false; return; }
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
        float lim = WorldSettings.FarPlayLimit;
        nx = Mathf.Clamp(nx, -lim, lim);
        nz = Mathf.Clamp(nz, -lim, lim);

        if(Flying && GetParent() is Main owner && owner.Creative)
        {
            float up=(FlyUp||WantsJump||Input.IsKeyPressed(Key.Space))?1:0;
            float down=(FlyDown||Input.IsKeyPressed(Key.Shift))?1:0;
            WantsJump=false;VelY=0;Grounded=false;
            float y=Mathf.Clamp(Position.Y+(up-down)*WorldSettings.MoveSpeed*dt,TerrainNoise.HeightAtFar(nx,nz)+WorldSettings.EyeHeight,2200);
            var hit=MoveAndCollide(new Vector3(nx,y,nz)-Position);SolidContact=hit!=null;
            Speed=new Vector2(Position.X-p0.X,Position.Z-p0.Z).Length()/Mathf.Max(dt,.0001f);Rotation=new Vector3(0,Yaw,0);AnimateCamera(dt,kx);return;
        }
        var limited=TerrainWalk.Limit(new Vector2(Position.X,Position.Z),new Vector2(nx,nz),TerrainNoise.HeightAtFar);
        nx=limited.X;nz=limited.Y;
        // ---- vertical motion: terrain-following while grounded, gravity while airborne ----
        float gyNew = TerrainNoise.HeightAtFar(nx, nz) + WorldSettings.EyeHeight;
        bool jump = WantsJump || Input.IsKeyPressed(Key.Space);
        WantsJump = false;
        if (jump && Grounded)
        {
            VelY = JumpSpeed;
            Grounded = false;
            _landDip += 0.07f;               // anticipation crouch before the launch
        }
        if (Grounded && Position.Y - gyNew > 0.9f) { Grounded = false; VelY = 0f; } // stepped off a ledge

        float ny;
        bool landedNow = false;
        float impact = 0f;
        if (Grounded)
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
                landedNow = impact > 0.5f;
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

        float gy = TerrainNoise.HeightAtFar(Position.X, Position.Z) + WorldSettings.EyeHeight;
        if (Grounded || Position.Y < gy)
        {
            if (!Grounded) { Grounded = true; VelY = 0f; }
            Position = new Vector3(Position.X, gy, Position.Z);
        }
        Rotation = new Vector3(0, Yaw, 0);

        Speed = Mathf.Min(new Vector2(Position.X - p0.X, Position.Z - p0.Z).Length() / Mathf.Max(dt, 0.0001f), WorldSettings.MoveSpeed * 1.3f);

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
    public ResourceGenerator NearestTreeInView(System.Collections.Generic.List<ResourceGenerator> trees)
    {
        // Use the same rendered center ray for the reticle and the CHOP action.
        // Physics finds the first solid obstruction. The trunk's rendered triangles
        // then reject the wider walking collider's empty corners and tapered edge.
        var origin = Cam.GlobalPosition;
        var direction = -Cam.GlobalBasis.Z.Normalized();
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * WorldSettings.Reach, 1u | 2u);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return null;
        Node node = hit["collider"].AsGodotObject() as Node;
        while (node != null && node is not ResourceGenerator) node = node.GetParent();
        if (node is not ResourceGenerator tree || tree.Hp <= 0 || !tree.Visible) return null;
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
