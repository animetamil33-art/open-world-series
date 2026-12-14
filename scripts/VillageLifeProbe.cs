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
        var villagers=root.GetChildren().OfType<RoleVillager>().ToArray();
        var animals=root.GetChildren().OfType<VillageAnimal>().ToArray();
        foreach(var f in RoleAnimal.AllFiles)
        {
            var sc=GD.Load<PackedScene>($"res://assets/animals/{f}.glb");
            GD.Print($"OWSANIMALLOAD file={f} ok={(sc!=null)}");
            Check(sc!=null,$"his model {f}.glb loads as a scene");
        }
        Check(animals.All(a=>a.GetChildren().OfType<Node3D>().Any(n=>n.Name.ToString().StartsWith("Role_"))),"every animal body is his GLB model, never a fallback");
        Check(animals.Select(a=>a.Species).Distinct().Count()>=5,"cow, goat, hen, sheep and rooster all present in one village");
        Check(animals.All(a=>a.Anim!=null&&a.Anim.HasAnimation("Idle")&&a.Anim.HasAnimation("Walk")),"every animal model carries Idle and Walk");
        // proof that his animations actually bind: play Walk on one animal and watch a leg bone rotate
        if (animals.Length > 0 && animals[0].Anim != null)
        {
            var a0 = animals[0];
            var bone = a0.FindChildren("*", "Node3D", true, false).OfType<Node3D>().FirstOrDefault(n => n.Name.ToString().StartsWith("LegFL"))
                       ?? a0.FindChildren("*", "Node3D", true, false).OfType<Node3D>().FirstOrDefault(n => n.Name.ToString().StartsWith("Leg"));
            if (bone != null)
            {
                a0.SetProcess(false);
                var before = bone.Rotation;
                var wa = a0.Anim.GetAnimation("Walk");
                GD.Print($"OWSANIMPROOF {a0.Name} animPath={a0.Anim.GetPath()} root={a0.Anim.RootNode} bonePath={bone.GetPath()} track0={(wa != null && wa.GetTrackCount() > 0 ? wa.TrackGetPath(0).ToString() : "none")} tracks={wa?.GetTrackCount()}");
                a0.Anim.Play("Walk");
                a0.Anim.Seek(0.10, true);
                var s1 = bone.Rotation;
                a0.Anim.Seek(0.55, true);
                var s2 = bone.Rotation;
                a0.Anim.Seek(0.95, true);
                var s3 = bone.Rotation;
                GD.Print($"OWSANIMPROOF {a0.Name} seekA={s1} seekB={s2} seekC={s3} deltaAB={s1.DistanceTo(s2):F4} deltaAC={s1.DistanceTo(s3):F4}");
                a0.Anim.Seek(0.0, true);
                for (int i = 0; i < 25; i++) await F();
                var mid = bone.Rotation;
                for (int i = 0; i < 25; i++) await F();
                var after = bone.Rotation;
                GD.Print($"OWSANIMPROOF {a0.Name} bone={bone.Name} before={before} mid={mid} after={after} moved={before.DistanceTo(after):F4} midMoved={before.DistanceTo(mid):F4} playing={a0.Anim.CurrentAnimation}");
                a0.SetProcess(true);
            }
            else GD.Print($"OWSANIMPROOF {a0.Name} no leg node found");
        }
        // frames from the player's own camera, standing where he would stand, so the ground is lit and the
        // village reads normally. A hen, a goat and the merchant, each seeked to a mid-walk pose.
        {
            var targets = new System.Collections.Generic.List<(Node3D node, AnimationPlayer anim, string name, string clip)>();
            foreach (var want in new[] { "Hen", "Goat", "Cow" })
            {
                var a = animals.FirstOrDefault(x => x.Name.ToString().StartsWith(want));
                if (a != null && a.Anim != null) targets.Add((a, a.Anim, want, "Walk"));
            }
            var merch = villagers.FirstOrDefault(v => v.Role == "merchant");
            if (merch != null && merch.Anim != null) targets.Add((merch, merch.Anim, "Merchant", "Idle"));
            WorldEnvironment we = null;
            foreach (var n in Game.GetTree().Root.FindChildren("*", "WorldEnvironment", true, false).OfType<WorldEnvironment>()) { we = n; break; }
            foreach (var t in targets)
            {
                if (!t.anim.HasAnimation(t.clip)) continue;
                t.node.SetProcess(false);
                t.anim.Play(t.clip);
                var at = t.node.GlobalPosition;
                var dir = new Vector3(0.75f, 0f, 0.66f).Normalized();
                p.SetProcess(false);
                p.Cam.GlobalPosition = at + dir * 2.4f + Vector3.Up * 1.35f;
                p.Cam.LookAt(at + Vector3.Up * 0.62f);
                for (int i2 = 0; i2 < 6; i2++) await F();
                t.anim.Seek(0.55, true);
                for (int i2 = 0; i2 < 2; i2++) await F();
                var img = GetViewport().GetTexture().GetImage();
                var path = $"/downloads/b143-{t.name.ToLower()}-close.png";
                img.SavePng(path);
                GD.Print($"OWSANIMFRAME {t.name} clip={t.clip} saved={path}");
                if (t.name == "Hen")
                {
                    var houses = Game.GetTree().Root.FindChildren("Building", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
                    var pc = p.Cam.GlobalPosition;
                    MeshInstance3D house = null; float bestD = 1e9f;
                    foreach (var h in houses)
                    {
                        var pn = h.GetParent()?.Name.ToString() ?? "";
                        if (!(pn.Contains("cottage") || pn.Contains("family_house") || pn.Contains("inn") || pn.Contains("bakery"))) continue;
                        float d = h.GlobalPosition.DistanceTo(pc);
                        if (d < bestD) { bestD = d; house = h; }
                    }
                    GD.Print($"OWSHOUSE count={houses.Count} chosen={(house == null ? "none" : house.GetParent()?.Name.ToString())} dist={bestD:F1}");
                    if (house != null)
                    {
                        var hb = house.GlobalTransform * house.GetAabb();
                        var hc = hb.GetCenter();
                        var dir2 = new Vector3(0.8f, 0f, 0.6f).Normalized();
                        p.Cam.GlobalPosition = hc + dir2 * 9f + Vector3.Up * 2.4f;
                        p.Cam.LookAt(hc);
                        for (int i7 = 0; i7 < 8; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b145-house-day.png");
                        GD.Print($"OWSFRAME house-day cam=({p.Cam.GlobalPosition.X:F1},{p.Cam.GlobalPosition.Y:F1},{p.Cam.GlobalPosition.Z:F1}) centre=({hc.X:F1},{hc.Y:F1},{hc.Z:F1}) size=({hb.Size.X:F1},{hb.Size.Y:F1},{hb.Size.Z:F1})");
                        HeroModels.SetPalette(0f, 1f, 1f, out int touched);
                        for (int i7 = 0; i7 < 4; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b143-house-day-nolift.png");
                        GD.Print($"OWSFRAME house-day-nolift materials={touched}");
                        HeroModels.SetPalette(0.10f, 0.85f, 1.15f, out int touched2);
                        for (int i7 = 0; i7 < 3; i7++) await F();
                        GD.Print($"OWSFRAME palette restored materials={touched2}");
                        p.Cam.GlobalPosition = hc + dir2 * 34f + Vector3.Up * 6f;
                        p.Cam.LookAt(hc);
                        for (int i7 = 0; i7 < 8; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b143-house-far.png");
                        GD.Print("OWSFRAME house-far saved");
                        var doorNode = house.GetParent()?.FindChild("Door", true, false) as Node3D;
                        var inside = new Vector3(hc.X, hb.Position.Y + 1.45f, hc.Z);
                        var look = doorNode != null ? doorNode.GlobalPosition + Vector3.Up * 1.0f : hc;
                        Game.GameMinutes = 700;
                        p.Cam.GlobalPosition = inside;
                        p.Cam.LookAt(look);
                        for (int i7 = 0; i7 < 10; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b145-room-1140.png");
                        GD.Print($"OWSFRAME room-1140 cam=({inside.X:F1},{inside.Y:F1},{inside.Z:F1}) look=({look.X:F1},{look.Y:F1},{look.Z:F1}) door={(doorNode == null ? "none" : "yes")}");
                        Game.GameMinutes = 1260;
                        for (int i7 = 0; i7 < 10; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b145-room-2100.png");
                        GD.Print("OWSFRAME room-2100 saved");
                        p.Cam.GlobalPosition = hc + dir2 * 9f + Vector3.Up * 2.4f;
                        p.Cam.LookAt(hc);
                        for (int i7 = 0; i7 < 10; i7++) await F();
                        GetViewport().GetTexture().GetImage().SavePng("/downloads/b145-house-night.png");
                        GD.Print("OWSFRAME house-night saved");
                        Game.GameMinutes = 700;
                        for (int i7 = 0; i7 < 4; i7++) await F();
                    }
                }
                t.node.SetProcess(true);
                p.SetProcess(true);
            }
        }
        // the pale-blue patch: at this village spot, the water numbers around the hen, and whether props standing
        // there are above or below the surface level
        {
            var hen = animals.FirstOrDefault(x => x.Name.ToString().StartsWith("Hen")) ?? animals.FirstOrDefault();
            var c = hen != null ? hen.GlobalPosition : p.GlobalPosition;
            int wetCells = 0, wetAboveTerrain = 0, dry = 0;
            float minGap = 999f, maxGap = -999f;
            for (int dz = -4; dz <= 4; dz++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    float wx = c.X + dx * 1.5f, wz = c.Z + dz * 1.5f;
                    double lvl = Gen10Terrain.WaterLevel(wx, wz);
                    double h = Gen10Terrain.Height(wx, wz);
                    double mask = Gen10Terrain.Mask(wx, wz);
                    double sd = Gen10Terrain.SignedD(wx, wz);
                    float gap = (float)(lvl - h);
                    if (sd > 0.03) { wetCells++; if (gap < 0f) wetAboveTerrain++; minGap = Mathf.Min(minGap, gap); maxGap = Mathf.Max(maxGap, gap); }
                    else dry++;
                    if (dx == 0 && dz == 0)
                        GD.Print($"OWSWETSPOT centre=({wx:F1},{wz:F1}) level={lvl:F3} height={h:F3} mask={mask:F3} signed={sd:F3} gap={gap:F3}");
                }
            GD.Print($"OWSWETSPOT cells=81 wet={wetCells} dry={dry} wetWithGroundAboveLevel={wetAboveTerrain} gapMin={(minGap > 900 ? -999 : minGap):F3} gapMax={(maxGap < -900 ? -999 : maxGap):F3}");
            int propsHere = 0, propsBelowLevel = 0;
            foreach (var mi in Game.GetTree().Root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                var nm = mi.Name.ToString().ToLower();
                if (!(nm.Contains("grass") || nm.Contains("rock") || nm.Contains("stone") || nm.Contains("bush"))) continue;
                var gp = mi.GlobalPosition;
                if (Mathf.Abs(gp.X - c.X) > 7f || Mathf.Abs(gp.Z - c.Z) > 7f) continue;
                propsHere++;
                if (gp.Y < Gen10Terrain.WaterLevel(gp.X, gp.Z)) propsBelowLevel++;
            }
            // is the terrain drawn under this spot at all? the pale patch reads as sky, so check the tile
            {
                int kx = Mathf.FloorToInt(c.X / 42f), kz = Mathf.FloorToInt(c.Z / 42f);
                var terr = Game.GetTree().Root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>()
                    .Where(n => n.Name.ToString().StartsWith("Far_") || n.Name.ToString().StartsWith("Terrain")).Take(400).ToList();
                int covering = 0, visibleOfThose = 0;
                foreach (var mi in terr)
                {
                    if (mi.Mesh == null) continue;
                    var a = mi.GlobalTransform * mi.GetAabb();
                    if (!(c.X >= a.Position.X && c.X <= a.End.X && c.Z >= a.Position.Z && c.Z <= a.End.Z)) continue;
                    covering++; if (mi.Visible) visibleOfThose++;
                    GD.Print($"OWSTERRAIN covers name={mi.Name} visible={mi.Visible} layers={mi.Layers} aabbY=[{a.Position.Y:F1},{a.End.Y:F1}]");
                }
                GD.Print($"OWSTERRAIN spot=({c.X:F1},{c.Z:F1}) chunk={kx},{kz} scanned={terr.Count} covering={covering} visibleOfThose={visibleOfThose}");
            }
            // everything drawn within 12 m of the hen, named, so whatever covers the ground is identified
            foreach (var mi in Game.GetTree().Root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                var a = mi.GlobalTransform * mi.GetAabb();
                var mid = a.GetCenter();
                if (new Vector2(mid.X - c.X, mid.Z - c.Z).Length() > 12f) continue;
                if (a.Size.Y > 40f || a.Size.X > 200f) continue;
                GD.Print($"OWSNEAR name={mi.Name} parent={mi.GetParent()?.Name} vis={mi.Visible} y=[{a.Position.Y:F2},{a.End.Y:F2}] size=({a.Size.X:F1},{a.Size.Y:F1},{a.Size.Z:F1})");
            }
            // walk the ground the hen frame actually shows: biome and ground colour every 6 m out to 60 m
            for (int step = 0; step <= 10; step++)
            {
                float d = step * 6f;
                float bx = c.X - 0.75f * d, bz = c.Z - 0.66f * d;
                float bh = (float)Gen10Terrain.Height(bx, bz);
                var bb = BiomeGenerator.BiomeAt(bx, bz, bh, 0.2f);
                var bc = BiomeGenerator.GroundColorAt(bx, bz, bh, 0.2f);
                GD.Print($"OWSBIOME d={d:F0} at=({bx:F0},{bz:F0}) h={bh:F2} biome={bb} colour={bc.ToHtml()}");
            }
            var biomeHere = BiomeGenerator.BiomeAt(c.X, c.Z, c.Y, 0.2f);
            var groundCol = BiomeGenerator.GroundColorAt(c.X, c.Z, c.Y, 0.2f);
            GD.Print($"OWSWETSPOT propsNear={propsHere} propsBelowSurfaceLevel={propsBelowLevel} henY={(hen != null ? hen.GlobalPosition.Y : 0f):F2} biome={biomeHere} groundColour={groundCol.ToHtml()}");
        }
        var kind=(StructureField.ClusterKind)(int)root.GetMeta("life_kind");
        var huts=root.GetMeta("life_huts").AsVector2Array().ToList();
        GD.Print($"OWSLIFE site={centre} kind={kind} villagers={villagers.Length} animals={string.Join(',',animals.Select(a=>a.Name.ToString()))}");
        foreach(var v in villagers)GD.Print($"OWSLIFE {v.Name} route {string.Join(';',v.Route)}");
        foreach(var a in animals)GD.Print($"OWSLIFE {a.Name} home={a.Home} R={a.SafePatchRadius}");
        Check(villagers.Length==3 && animals.Any(a=>a.Name=="Cow")&&animals.Any(a=>a.Name=="Goat")&&animals.Any(a=>a.Name.ToString().StartsWith("Hen")),"three role villagers plus cow, goat and hen are present");
        Check(villagers.Select(v=>v.Role).Distinct().Count()==villagers.Length,"the three roles in a village are different");
        Check(villagers.All(v=>v.Anim!=null && v.Anim.HasAnimation("Idle") && v.Anim.HasAnimation("Walk") && v.Anim.HasAnimation(v.ActionName)),"every villager has Idle, Walk and its own role action");
        foreach(var v in villagers)GD.Print($"OWSLIFE role={v.Role} action={v.ActionName} length={v.ActionLength:F2} scale={((Node3D)v.GetChild(0)).Scale.Y:F3}");
        var one=villagers[0];one.ForceAction();
        Check(one.ActionPlaying && one.Anim.CurrentAnimation==one.ActionName,"role action actually plays on the model");
        one.EndAction();
        Check(!root.FindChildren("Villager1","Node3D",true,false).Any() && !root.FindChildren("Villager2","Node3D",true,false).Any(),"no blocky walkers left in the village");
        Check(!root.FindChildren("*","CollisionObject3D",true,false).Any(),"no collision objects in any villager or animal");
        bool routes=villagers.Length>0;
        foreach(var v in villagers)
            for(int j=0;j<v.Route.Length;j++)for(int k=0;k<=60;k++)
                routes &= StructureField.LifeClear(centre,v.Route[j].Lerp(v.Route[(j+1)%v.Route.Length],k/60f),kind,huts,.45f);
        Check(routes,"whole villager loops stay dry and clear of huts, well and fences at 60 samples per segment");
        if(System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsperf")>=0)
        {
            async Task<double> Span(int frames){var t0=Godot.Time.GetTicksUsec();for(int i=0;i<frames;i++)await F();return (Godot.Time.GetTicksUsec()-t0)/1000.0/frames;}
            for(int i=0;i<30;i++)await F();
            double withAnimals=await Span(600);
            var live=animals.Where(a=>GodotObject.IsInstanceValid(a)).ToArray();
            foreach(var a in live)a.ProcessMode=ProcessModeEnum.Disabled;
            for(int i=0;i<10;i++)await F();
            double withoutAnimals=await Span(600);
            GD.Print($"OWSPERF animals={live.Length} ms_per_frame_with={withAnimals:F3} without={withoutAnimals:F3} delta={(withAnimals-withoutAnimals):F3} ms (headless CPU only)");
            GetTree().Quit(0);return;
        }
        bool graphical=DisplayServer.GetName()!="headless";
        if(!graphical)
        {
        var old=animals.Select(a=>a.Position).ToArray();
        var starts=villagers.Select(a=>a.Position).ToArray();
        for(int i=0;i<480;i++)await F();
        foreach(var v in villagers)GD.Print($"OWSLIFE walk role={v.Role} moved={v.Position.DistanceTo(starts[villagers.ToList().IndexOf(v)]):F2} turns={v.Turns} actions={v.ActionsPlayed}");
        Check(villagers.All(v=>v.Position.DistanceTo(starts[villagers.ToList().IndexOf(v)])>0.25f),"every role villager walks its loop");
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
            Check(v.Position.DistanceTo(was)<.03f,"villager stops instead of walking into the player");
        }
        }
        if(graphical)
        {
            var streamer=GetTree().Root.FindChild("TerrainFar",true,false) as FarTerrainStreamer;
            var stand=centre+new Vector2(-4.2f,9.4f);
            p.Position=Local(stand,G(stand)+WorldSettings.EyeHeight);
            for(int n=0;n<300;n++){await F(); if(n>18&&streamer.Settled&&streamer.HasCompleteCoverage(new(p.X,p.Z)))break;}
            p.Cam.Fov=70; p.Cam.LookAt(Local(centre,G(centre)+1.15f));
            for(int n=0;n<8;n++)await F();
            using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b121-village-walk.png");
            // One eye-height frame per villager, so each is legible.
            var cl=new Vector3(centre.X-(float)WorldOrigin.X,0,centre.Y-(float)WorldOrigin.Z);
            bool animalsOnly=System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsanimalsonly")>=0;
            foreach(var v in villagers)
            {
                if(animalsOnly)break;
                var vp=v.GlobalPosition;
                var dir=new Vector3(vp.X-cl.X,0,vp.Z-cl.Z);
                if(dir.LengthSquared()<0.04f)dir=Vector3.Back;
                dir=dir.Normalized();
                p.Cam.GlobalPosition=new Vector3(vp.X+dir.X*4.6f,vp.Y+1.70f,vp.Z+dir.Z*4.6f);
                p.Cam.Fov=62;p.Cam.LookAt(new Vector3(vp.X,vp.Y+0.95f,vp.Z));
                for(int n=0;n<8;n++)await F();
                GD.Print($"OWSLIFE shot role={v.Role} dist={p.Cam.GlobalPosition.DistanceTo(vp):F1} dy={p.Cam.GlobalPosition.Y-vp.Y:F2}");
                using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng($"/downloads/b121-v-{v.Role}.png");
            }
            {
                var g12=villagers.FirstOrDefault(x=>x.Role=="guard")??villagers[0];
                var gp=g12.GlobalPosition;
                var gd=new Vector3(gp.X-cl.X,0,gp.Z-cl.Z);
                if(gd.LengthSquared()<0.04f)gd=Vector3.Back;
                gd=gd.Normalized();
                p.Cam.GlobalPosition=new Vector3(gp.X+gd.X*11f,gp.Y+1.70f,gp.Z+gd.Z*11f);
                p.Cam.Fov=62;p.Cam.LookAt(new Vector3(gp.X,gp.Y+0.95f,gp.Z));
                for(int n=0;n<8;n++)await F();
                GD.Print($"OWSLIFE shot12 role={g12.Role} dist={p.Cam.GlobalPosition.DistanceTo(gp):F1}");
                using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b121-guard-12m.png");
            }
            {
                var an=root.GetChildren().OfType<VillageAnimal>().ToArray();
                GD.Print($"OWSLIFE animals={string.Join(',',an.Select(a=>a.Name+":"+a.Species+":"+a.ActionName))}");
                if(an.Length>0)
                {
                    var mid=Vector3.Zero;foreach(var a in an)mid+=a.GlobalPosition;mid/=an.Length;
                    var md=new Vector3(mid.X-cl.X,0,mid.Z-cl.Z);if(md.LengthSquared()<0.04f)md=Vector3.Back;md=md.Normalized();
                    // all three species in one eye-height frame, standing off the yard side
                    var spread=6.6f;
                    p.Cam.GlobalPosition=new Vector3(mid.X+md.X*spread,mid.Y+1.70f,mid.Z+md.Z*spread);
                    p.Cam.Fov=70;p.Cam.LookAt(new Vector3(mid.X,mid.Y+0.55f,mid.Z));
                    for(int n=0;n<12;n++)await F();
                    using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b123-animals-close.png");
                    foreach(var a in an)
                    {
                        var gp2=a.GlobalPosition;
                        var d2=new Vector3(gp2.X-cl.X,0,gp2.Z-cl.Z);if(d2.LengthSquared()<0.04f)d2=Vector3.Back;d2=d2.Normalized();
                        p.Cam.GlobalPosition=new Vector3(gp2.X+d2.X*3.0f,gp2.Y+1.10f,gp2.Z+d2.Z*3.0f);
                        p.Cam.Fov=55;p.Cam.LookAt(new Vector3(gp2.X,gp2.Y+0.35f,gp2.Z));
                        for(int n=0;n<10;n++)await F();
                        using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng($"/downloads/b123-animal-{a.Species}.png");
                    }
                    var first=an[0];var ap=first.GlobalPosition;
                    p.Cam.GlobalPosition=new Vector3(ap.X+md.X*2.3f,ap.Y+0.40f,ap.Z+md.Z*2.3f);
                    p.Cam.Fov=62;p.Cam.LookAt(new Vector3(ap.X,ap.Y+0.10f,ap.Z));
                    for(int n=0;n<10;n++)await F();
                    using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b123-animals-feet.png");
                    GD.Print($"OWSLIFE animalframes mid=({mid.X:F1},{mid.Y:F1},{mid.Z:F1}) spread={spread}");
                }
            }
            var act=villagers.OrderBy(v=>v.GlobalPosition.DistanceTo(p.Cam.GlobalPosition)).First();
            var near=act.GlobalPosition;
            var look=new Vector3(near.X,near.Y+0.95f,near.Z);
            var back=(near-new Vector3(centre.X-(float)WorldOrigin.X,0,centre.Y-(float)WorldOrigin.Z)).Normalized();
            if(back.LengthSquared()<0.01f)back=Vector3.Back;
            p.Cam.GlobalPosition=near+back*3.1f+Vector3.Up*1.30f;
            p.Cam.Fov=60;p.Cam.LookAt(look);
            for(int n=0;n<10;n++)await F();
            using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b121-villager-close.png");
            act.ForceAction();
            for(int n=0;n<24;n++)await F();
            GD.Print($"OWSLIFE frame action={act.Role}/{act.ActionName} playing={act.ActionPlaying} anim={act.Anim.CurrentAnimation}");
            using(var image=Game.GetViewport().GetTexture().GetImage()) image.SavePng("/downloads/b121-village-action.png");
        }
        GD.Print($"OWSLIFEDONE pass={passes} fail={errors}"); GetTree().Quit(errors==0?0:1);
    }
}
