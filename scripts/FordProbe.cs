using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OpenWorldSeries;

public partial class FordProbe : Node
{
    public Main Game;
    int failures;
    void Check(bool ok, string name) { GD.Print($"OWSFORD {(ok ? "PASS" : "FAIL")} {name}"); if (!ok) failures++; }
    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task Settle()
    {
        var st = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 400; i++)
        {
            await Frame();
            if (i >= 20 && st.Settled && st.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) return;
        }
        Check(false, "terrain settled");
    }
    async Task TestStump(Player p)
    {
        Vector3 Local(Vector2 pt, float y) => new(pt.X - (float)WorldOrigin.X, y, pt.Y - (float)WorldOrigin.Z);
        Vector2 Logical(Node3D o) => new(o.GlobalPosition.X+(float)WorldOrigin.X,o.GlobalPosition.Z+(float)WorldOrigin.Z);
        float G(Vector2 pt) => Gen10Terrain.HeightD(pt.X, pt.Y);
        // Exercise the normal equipped-axe action on an ordinary imported resource tree.
        Game.HasAxe = true; Game.SelectedSlot = 0; Game.HotbarItems[0] = "axe";
        Game.RefreshHud();
        var axeTrees = Game.World.Vegetation.Trees.Where(t => GodotObject.IsInstanceValid(t) && t.ImportedVisual
            && !t.Registry && t.Hp>0 && t.IsVisibleInTree() && t.SolidTrunk.CollisionLayer==1)
            .OrderBy(t => t.GlobalPosition.DistanceSquaredTo(p.Position)).Take(20).ToList();
        ResourceGenerator axeTree = null;
        Vector2 axeStand = default;
        foreach (var candidate in axeTrees)
        {
            foreach (var dir in new[] {Vector2.Right,Vector2.Left,Vector2.Up,Vector2.Down})
            {
                var stand = Logical(candidate)+dir*2.3f;
                if (Gen10Terrain.WetD(stand.X,stand.Y)) continue;
                p.Position = Local(stand,G(stand)+WorldSettings.EyeHeight);
                p.Cam.LookAt(candidate.GlobalPosition+Vector3.Up*1.35f);
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                if (p.NearestTreeInView(Game.World.Vegetation.Trees,Game.StrikeReach)!=candidate) continue;
                if (Game.Structs.AimedOrchard(p.Cam,Game.StrikeReach)!=null) continue;
                axeTree=candidate; axeStand=stand; break;
            }
            if (axeTree!=null) break;
        }
        Check(Game.AxeEquipped && axeTree!=null,"equipped axe targets an ordinary supplied tree trunk");
        if (axeTree!=null)
        {
            var spot=Logical(axeTree);
            var toward=(spot-axeStand).Normalized();
            var view=axeStand-toward*0.65f+new Vector2(-toward.Y,toward.X)*0.45f;
            async Task Shot(string name)
            {
                p.Position=Local(view,G(view)+1.64f);
                p.Cam.LookAt(axeTree.GlobalPosition+Vector3.Up*0.55f);
                for(int n=0;n<4;n++) await Frame();
                using var image=Game.GetViewport().GetTexture().GetImage(); image.SavePng(name);
                p.Position=Local(axeStand,G(axeStand)+WorldSettings.EyeHeight);
                p.Cam.LookAt(axeTree.GlobalPosition+Vector3.Up*1.35f);
                await Frame();
            }
            await Shot("/downloads/b104-stump-before.png");
            int wood0=Game.Wood, hits=0, expected=WorldRules.ChopDamage(Game.CurrentWorld)+WorldRules.AxeBonus;
            bool realAxe=true;
            while (axeTree.Hp>0 && hits<8)
            {
                p.Cam.LookAt(axeTree.GlobalPosition+Vector3.Up*1.35f);
                int hp=axeTree.Hp, wood=Game.Wood;
                Game.Chop();
                realAxe &= hp-axeTree.Hp==expected && Game.Wood-wood>=6 && Game.Wood-wood<=9;
                hits++;
                await Frame();
            }
            var standingMesh=axeTree.Visual.GetChild<MeshInstance3D>(0);
            bool Felled() => axeTree.Hp<=0 && !standingMesh.IsVisibleInTree() && axeTree.SolidTrunk.CollisionLayer==0;
            GD.Print($"OWSAXE hits={hits} wood={Game.Wood-wood0} hp={axeTree.Hp} standing={standingMesh.IsVisibleInTree()} collision={axeTree.SolidTrunk.CollisionLayer}");
            Check(realAxe && hits>0 && Felled(),"equipped swings grant wood and remove the tree and its collider");
            var stump=axeTree.Stump;
            bool HasStump() => stump!=null && stump.IsVisibleInTree() && stump.GetChildCount()==0 && stump.Position==Vector3.Zero
                && stump.GetAabb().End.Y <= 0.43f && stump.Mesh.GetFaces().Length/3 == 130;
            Check(HasStump(),"felled tree leaves a low 130-triangle decorative mesh with no physics body");
            int afterWood=Game.Wood;
            const string axePath="user://probe_b104_axe.json";
            bool savedAxe=WorldSaveManager.Save(Game.CollectSave(),axePath);
            var disk=WorldSaveManager.Load(axePath); DirAccess.RemoveAbsolute(axePath);
            axeTree.Hp=ResourceGenerator.MaxHp; axeTree.Visible=true; Game.Wood=0;
            if (disk!=null) Game.ApplySave(disk,true);
            Check(savedAxe && disk?.chopped?.Contains(axeTree.Id)==true && Felled() && Game.Wood==afterWood,
                "disk reload restores felled resource ID, hidden mesh, disabled collision and wood");
            Check(HasStump() && axeTree.GetChildren().Count(n=>n.Name=="Stump")==1,"existing felled save restores exactly one stump on the old resource spot");
            await Shot("/downloads/b104-stump-after-reload.png");
            p.Position=Local(axeStand,G(axeStand)+WorldSettings.EyeHeight);
            p.Cam.LookAt(axeTree.GlobalPosition+Vector3.Up*1.35f);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(p.NearestTreeInView(Game.World.Vegetation.Trees,Game.StrikeReach)!=axeTree,"reloaded tree cannot be targeted again");
            var stumpFrom=axeTree.GlobalPosition+Vector3.Up*0.26f-Vector3.Right;
            var stumpTo=stumpFrom+Vector3.Right*2.0f;
            var ray=PhysicsRayQueryParameters3D.Create(stumpFrom,stumpTo,1u|2u);
            var hit=p.GetWorld3D().DirectSpaceState.IntersectRay(ray);
            Check(hit.Count==0,"horizontal physics ray crosses the felled resource spot at stump height");
            int treeId=axeTree.Id;
            Game.Rebase(-4200,0);
            await Settle();
            var rebased=Game.World.Vegetation.Trees.FirstOrDefault(t=>GodotObject.IsInstanceValid(t) && t.Id==treeId);
            bool restored=rebased!=null && rebased.Hp<=0 && rebased.Stump!=null && rebased.Stump.IsVisibleInTree()
                && Logical(rebased).DistanceTo(spot)<0.002f && rebased.Stump.GlobalPosition.DistanceTo(rebased.GlobalPosition)<0.001f;
            Check(restored,"floating origin rebuilds the saved stump at the same logical resource spot");
            if (rebased!=null)
            {
                // Age the existing timestamp to exercise the normal timer without a wall-clock wait.
                rebased.FelledAtMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-Main.RegrowMs-1000;
                var away=spot-toward*4.5f;
                p.Position=Local(away,G(away)+WorldSettings.EyeHeight);
                for(int i=0;i<160 && rebased.Hp<=0;i++) await Frame();
                Check(rebased.Hp==ResourceGenerator.MaxHp && rebased.Visual.IsVisibleInTree() && rebased.Stump!=null
                    && !rebased.Stump.Visible && rebased.SolidTrunk.CollisionLayer==1,
                    "the ordinary regrowth timer replaces the stump with the standing tree and its collider");
            }
        }
    }
    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false);
        Game.CurrentWorld.clockRunning = false; Game.GameMinutes = 640;
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsstumpcheck")>=0)
        {
            p.Position=LocalForStump(new Vector2(-3298f,574f));
            await Settle();
            await TestStump(p);
            GD.Print($"OWSSTUMPDONE fail={failures}"); GetTree().Quit(failures==0 ? 0 : 1); return;
        }
        Vector3 LocalForStump(Vector2 v) => new(v.X-(float)WorldOrigin.X,Gen10Terrain.HeightD(v.X,v.Y)+WorldSettings.EyeHeight,v.Y-(float)WorldOrigin.Z);
        float best = float.MaxValue; StructureField.Ford chosen = default;
        int pairs = 0, count = 0, marked = 0;
        StructureField.FordMarkerSite sa = default, sb = default;
        for (int j = -10; j <= 10; j++)
            for (int i = -10; i <= 10; i++)
            {
                if (!StructureField.TrackPartner(i, j, out int pi, out int pj, out float ax, out float az, out float bx, out float bz, out float len)
                    || !StructureField.LaysTrack(i, j, pi, pj) || len < 34f) continue;
                pairs++;
                ulong h = StructureField.Hash((ulong)(uint)WorldSeedManager.Current ^ 0x5BE0CD19137E2179UL, i, j);
                var pts = StructureField.TrackPoints(ax, az, bx, bz, len, h, pi, pj).Points;
                var crossings = StructureField.FordsOnTrack(ax, az, pts);
                if (crossings.Count != 0)
                    Check(crossings.SequenceEqual(StructureField.FordsOnTrack(ax, az, pts)), "same seed produces identical crossings");
                foreach (var c in crossings)
                {
                    count++; var f = c.Span; var mid = (f.A + f.B) * 0.5f;
                    float d = mid.LengthSquared();
                    GD.Print($"OWSFORD candidate village {i},{j} pos={mid} len={f.Length:F1} dir={f.Along}");
                    var origin = new Vector2(ax, az);
                    if (!StructureField.TryFordMarkerSites(origin, pts, c.Start, c.End, out var a, out var b)) continue;
                    marked++;
                    Check(StructureField.TryFordMarkerSites(origin, pts, c.Start, c.End, out var a2, out var b2) && a == a2 && b == b2,
                        "marker placement is deterministic");
                    bool ReadsBank(StructureField.FordMarkerSite m, Vector2 entry)
                    {
                        var right = new Vector2(-m.TowardWater.Y, m.TowardWater.X);
                        var towardEntry = entry - m.Position;
                        return !Gen10Terrain.WetD(m.Position.X, m.Position.Y) && Mathf.Abs(right.Dot(towardEntry)) > 1.8f
                            && towardEntry.Dot(right * m.Inward) > 0f && towardEntry.Dot(m.TowardWater) > 0f;
                    }
                    Check(ReadsBank(a, f.A) && ReadsBank(b, f.B), "each marker stands on dry ground off its trail and its arrow points toward the entrance");
                    if (d < best) { best = d; chosen = f; sa = a; sb = b; }
                }
            }
        GD.Print($"OWSFORD search pairs={pairs} crossings={count} marked={marked}");
        if (marked == 0) { GetTree().Quit(1); return; }
        var ford = chosen; var c0 = (ford.A + ford.B) * 0.5f;
        Vector3 Local(Vector2 pt, float y) => new(pt.X - (float)WorldOrigin.X, y, pt.Y - (float)WorldOrigin.Z);
        float G(Vector2 pt) => Gen10Terrain.HeightD(pt.X, pt.Y);
        p.Position = Local(ford.A, G(ford.A) + WorldSettings.EyeHeight);
        var midLocal = Local(c0, 0f);
        Game.Structs.WarmFordPosition(midLocal.X, midLocal.Z);
        Check(Game.Structs.FordSurface(midLocal.X, midLocal.Z, out _), "crossing can be loaded before the surrounding village ring");
        await Settle();
        for (int i = 0; i < 36; i++) Game.Structs.Tick(p.Position, 1);
        Check(Game.Structs.FordSurface(c0.X - (float)WorldOrigin.X, c0.Y - (float)WorldOrigin.Z, out float deck)
            && Mathf.IsEqualApprox(deck, ford.Height(0.5f)), "live crossing uses the generated deck height");
        var tracks = Game.Structs.FindChildren("Track", "Node3D", true, false).OfType<Node3D>().ToList();
        int edgesTested = 0, ribbons = 0;
        bool joined = tracks.Count > 0, winding = joined;
        foreach (var track in tracks)
        {
            var pathMesh = track.GetNode("Path").GetChild<MeshInstance3D>(0).Mesh;
            var data = pathMesh.SurfaceGetArrays(0);
            var vertices = data[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = data[(int)Mesh.ArrayType.Index].AsInt32Array();
            var edges = new Dictionary<(int,int),int>();
            void Edge(int x, int y) { var e = (Math.Min(x,y), Math.Max(x,y)); edges[e] = edges.GetValueOrDefault(e)+1; }
            for (int k=0;k+2<indices.Length;k+=3)
            {
                int a=indices[k], b=indices[k+1], c=indices[k+2];
                Edge(a,b); Edge(b,c); Edge(c,a);
                winding &= (vertices[b]-vertices[a]).Cross(vertices[c]-vertices[a]).Y < 0f;
            }
            var boundary = new Dictionary<int,List<int>>();
            void Add(int a, int b) { if (!boundary.TryGetValue(a,out var list)) boundary[a] = list = new(); list.Add(b); }
            foreach (var e in edges.Where(e=>e.Value==1)) { Add(e.Key.Item1,e.Key.Item2); Add(e.Key.Item2,e.Key.Item1); }
            var seen = new HashSet<int>();
            foreach (int v in boundary.Keys)
            {
                if (!seen.Add(v)) continue;
                ribbons++;
                var stack = new Stack<int>(); stack.Push(v);
                while (stack.Count > 0) foreach(int next in boundary[stack.Pop()]) if(seen.Add(next)) stack.Push(next);
            }
            joined &= indices.Length>0 && edges.Values.All(n=>n==1 || n==2) && boundary.Values.All(l=>l.Count==2);
            edgesTested += edges.Count(e=>e.Value==2);
        }
        GD.Print($"OWSTRAIL tracks={tracks.Count} ribbons={ribbons} weldedEdges={edgesTested}");
        Check(joined && edgesTested>500, "live strips have shared interior edges and closed ribbon outlines");
        Check(winding, "all trail faces face up, with no folded joins");
        var entrances = Game.Structs.FindChildren("Entrance_*", "Node3D", true, false).OfType<Node3D>().ToList();
        bool clear = entrances.Count>0;
        foreach (var e in entrances)
        {
            var mesh = e.GetChild<MeshInstance3D>(0);
            var va = mesh.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var v = e.GlobalPosition;
            var o = new Vector2(v.X + (float)WorldOrigin.X,v.Z + (float)WorldOrigin.Z);
            var kind = (StructureField.ClusterKind)(int)e.GetMeta("entrance_kind");
            var hutSpots = e.GetMeta("entrance_huts").AsVector2Array().ToList();
            var points = e.GetMeta("entrance_points").AsVector2Array();
            float length = Enumerable.Range(1,points.Length-1).Sum(k=>points[k].DistanceTo(points[k-1]));
            bool realClear = va.All(p=>StructureField.EntranceClear(o,new Vector2(p.X,p.Z),kind,hutSpots));
            bool hitsHutPath = hutSpots.Any(h=>Mathf.Abs(h.Normalized().Cross(points[^1]))<0.005f && points[^1].Length()<h.Length()-3.3f);
            GD.Print($"OWSENTRANCE {e.GetParent().Name}/{e.Name} start={(bool)e.GetMeta("entrance_start")} kind={kind} length={length:F2} dry={realClear} hutPath={hitsHutPath}");
            clear &= realClear && hitsHutPath && e.GetChildCount()==1 && mesh.GetChildCount()==0 && length<=20f;
        }
        Check(clear,"village entrances touch a hut path and stay dry and clear of fixtures, with no new collision");
        bool correctSeams = entrances.Count>0;
        int seamsChecked = 0;
        foreach (var e in entrances)
        {
            var parts=e.Name.ToString().Split('_');
            var trackRoot=Game.Structs.GetNodeOrNull<Node3D>($"Village_{parts[1]}_{parts[2]}/Track/Path");
            if(trackRoot==null) continue; // the other endpoint can be out of the streamed ring
            var road=trackRoot.GetChild<MeshInstance3D>(0);
            var roadVertices=road.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var mesh=e.GetChild<MeshInstance3D>(0);
            var points=e.GetMeta("entrance_points").AsVector2Array();
            var inward=e.GetMeta("entrance_inward").AsVector2();
            var join=mesh.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array()
                .Where(v=>Mathf.Abs((new Vector2(v.X,v.Z)-points[0]).Dot(inward))<0.004f).ToArray();
            GD.Print($"OWSENTRANCE SEAM n={join.Length} start={points[0]} axis={inward} closest={string.Join(",",join.Select(v=>roadVertices.Min(w=>(mesh.GlobalPosition+v).DistanceTo(road.GlobalPosition+w)).ToString("F4")))}");
            // b146: the worn ribbon emits a 7-vertex row, so the seam is every vertex in that row; the old
            // "exactly 3" counted the three that used to happen to lie in the plane, not the row itself.
            correctSeams &= join.Length >= 3;
            seamsChecked++;
            correctSeams &= join.All(v=>roadVertices.Any(w=>(mesh.GlobalPosition+v).DistanceSquaredTo(road.GlobalPosition+w)<0.001f));
        }
        Check(correctSeams && seamsChecked>0,"entrance edge and existing trail vertices meet at the same position");
        if (entrances.Count>0)
        {
            var e = entrances.Where(x=>(bool)x.GetMeta("entrance_start")).FirstOrDefault() ?? entrances[0];
            var v = e.GlobalPosition;
            var o = new Vector2(v.X+(float)WorldOrigin.X,v.Z+(float)WorldOrigin.Z);
            var points = e.GetMeta("entrance_points").AsVector2Array();
            var a = o + points[0]; var b = o + points[^1];
            var axis = (b-a).Normalized(); var entranceSide = new Vector2(-axis.Y,axis.X);
            var stand = a - axis*9f + entranceSide*2.7f;
            p.Position = Local(stand,G(stand)+5.1f);
            await Settle();
            p.Cam.LookAt(Local(a.Lerp(b,0.42f),G(a.Lerp(b,0.42f))+0.5f));
            async Task EntranceShot(string path, bool show)
            {
                e.Visible=show;
                for(int n=0;n<8;n++) await Frame();
                using var image=Game.GetViewport().GetTexture().GetImage(); image.SavePng(path);
            }
            await EntranceShot("/downloads/b103-entrance-before.png",false);
            await EntranceShot("/downloads/b103-entrance-after.png",true);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(),"--owsentrancecheck")>=0)
            { GD.Print($"OWSENTRANCEDONE fail={failures}"); GetTree().Quit(failures == 0 ? 0 : 1); return; }
            p.Position=Local(ford.A,G(ford.A)+WorldSettings.EyeHeight);
            await Settle();
        }
        var markerA = Game.Structs.FindChild("TrailMarkerA", true, false) as MeshInstance3D;
        var markerB = Game.Structs.FindChild("TrailMarkerB", true, false) as MeshInstance3D;
        bool IsLive(MeshInstance3D mesh, StructureField.FordMarkerSite site) => mesh != null && mesh.Mesh != null
            && mesh.GlobalPosition.DistanceTo(Local(site.Position, site.GroundY)) < 0.05f && mesh.GetChildCount() == 0;
        Check(IsLive(markerA, sa) && IsLive(markerB, sb), "two live decorative meshes with no collision");
        Check(Gen10Terrain.WetD(c0.X, c0.Y), "river still runs below the deck");
        var h0 = ford.A - ford.Along * 0.65f;
        p.Position = Local(h0, G(h0) + WorldSettings.EyeHeight);
        p.Yaw = Mathf.Atan2(-ford.Along.X, -ford.Along.Y);
        p.SetProcess(true);
        float progress = 0, minHeightOnDeck = 100f;
        int ticks = 0;
        for (; ticks < 1200; ticks++)
        {
            p.MoveY = -1; await Frame();
            Vector2 now = new(p.X + (float)WorldOrigin.X, p.Z + (float)WorldOrigin.Z);
            progress = (now - ford.A).Dot(ford.Along);
            if (progress > 0.3f && progress < ford.Length - 0.3f)
                minHeightOnDeck = Mathf.Min(minHeightOnDeck, p.Position.Y - WorldSettings.EyeHeight - ford.Height(progress / ford.Length));
            if (progress > ford.Length + 0.5f) break;
        }
        p.MoveY = 0; p.SetProcess(false);
        GD.Print($"OWSFORD walked {progress:F2}/{ford.Length:F2}, feet vs stones {minHeightOnDeck:F3} ticks={ticks}");
        Check(progress > ford.Length + 0.5f && minHeightOnDeck > -0.12f && minHeightOnDeck < 0.3f, "player walks dry bank to bank without jumping or swimming");
        p.Position = Local(c0, ford.Height(0.5f) + WorldSettings.EyeHeight);
        p.Grounded = true;
        var save = Game.CollectSave();
        const string path = "user://probe-ford-roundtrip.json";
        bool saved = WorldSaveManager.Save(save, path);
        var loaded = WorldSaveManager.Load(path);
        DirAccess.RemoveAbsolute(path);
        if (loaded != null)
        {
            p.Position = Local(c0, G(c0) + WorldSettings.EyeHeight);
            Game.ApplySave(loaded, true);
        }
        Check(saved && loaded?.y != null && Mathf.Abs(p.Position.Y - (ford.Height(0.5f) + WorldSettings.EyeHeight)) < 0.12f, "saving on the stones and loading returns the player to the stones");
        var off = c0 + ford.Across * 2.5f;
        Check(Gen10Terrain.WetD(off.X, off.Y) && !Game.Structs.FordSurface(Local(off, 0).X, Local(off, 0).Z, out _), "water beside the crossing keeps normal swimming");
        async Task Shot(StructureField.FordMarkerSite site, Vector2 entry, string filename)
        {
            var stand = entry - site.TowardWater * 5.0f + (site.Position - entry).Normalized() * 0.22f;
            var target = site.Position.Lerp(c0, 0.18f);
            p.Position = Local(stand, G(stand) + WorldSettings.EyeHeight + 0.45f);
            p.Cam.LookAt(Local(target, site.GroundY + 1.15f));
            for (int i = 0; i < 5; i++) await Frame();
            using var image = Game.GetViewport().GetTexture().GetImage();
            image.SavePng(filename);
        }
        await Shot(sa, ford.A, "/downloads/b103-trail-marker-bank-a.png");
        await Shot(sb, ford.B, "/downloads/b103-trail-marker-bank-b.png");
        var variants = new int[12];
        for (int model = 0; model < 12; model++)
        {
            var mesh = StructureField.TrailTreeMesh(model);
            var faces = mesh?.GetFaces();
            variants[model] = (faces?.Length ?? 0) / 3;
            Check(mesh != null && mesh.GetSurfaceCount() == 1 && variants[model] > 0 && variants[model] < 5600
                && mesh.GetAabb().Size.Y > 3.5f, $"tree {model + 1:00} imported upright; triangles={variants[model]}");
        }
        var groups = Game.Structs.FindChildren("*Trees", "Node3D", true, false).OfType<Node3D>()
            .Where(g => g.Name == "TrailTrees" || g.Name == "VillageTrees").ToList();
        var trees = groups.SelectMany(g => g.GetChildren().OfType<MeshInstance3D>()).ToList();
        Check(groups.Any(g => g.Name == "TrailTrees") && groups.Any(g => g.Name == "VillageTrees")
            && groups.All(g => g.GetChildCount() <= (g.Name == "TrailTrees" ? StructureField.MaxTrailTrees : StructureField.MaxVillageTrees)), "trail and field groups exist and stay within their caps");
        Check(trees.Select(t => (int)t.GetMeta("tree_variant")).Distinct().Count() >= 6, "streamed trees use varied shapes");
        Check(trees.All(t => !Gen10Terrain.WetD(t.GlobalPosition.X + WorldOrigin.X, t.GlobalPosition.Z + WorldOrigin.Z)
            && t.GetChildCount() == 0), "decoration remains on dry land and adds no collision or harvest logic");
        var resources = Game.World.Vegetation.Trees.Where(t=>GodotObject.IsInstanceValid(t)).ToList();
        Check(resources.Count>0 && resources.All(t=>t.ImportedVisual && t.Visual.GetChild(0) is MeshInstance3D m && m.Name=="BilalTree"), "all live resource trees use supplied meshes");
        Check(resources.All(t=>t.Hp>0 || (!t.Visual.Visible && t.SolidTrunk.CollisionLayer==0)), "chopped records do not leave a floating mesh or solid stump");
        Check(trees.All(t=>Mathf.Abs(t.Scale.Y*t.GetAabb().End.Y-StructureField.ImportedTreeHeight)<0.02f)
            && resources.All(t=>t.Visual.GetChild(0) is MeshInstance3D m && Mathf.Abs(m.Scale.Y*m.GetAabb().End.Y-StructureField.ImportedTreeHeight)<0.02f), "trail, village and resource trees share the old reference height");
        var beforeShift = trees.ToDictionary(t => t, t => t.GlobalPosition);
        Game.Rebase(4200, 0);
        Check(beforeShift.All(e => e.Key.GlobalPosition.DistanceTo(e.Value - Vector3.Right * 4200f) < 0.002f), "tree placements move with the world origin");
        Game.Rebase(-4200, 0);
        var orchards = Game.Structs.FindChildren("AppleOrchard", "Node3D", true, false).OfType<Node3D>().ToList();
        Check(orchards.Count > 0, "streamed orchard found");
        if (orchards.Count == 0) { GetTree().Quit(1); return; }
        var orchard = orchards.OrderBy(o => o.GlobalPosition.DistanceSquaredTo(p.Position)).First();
        int[] countByVariant = {0,0,0,0};
        for (int v=0;v<4;v++)
        {
            var mesh=StructureField.OrchardMesh(v);
            Check(mesh != null && mesh.GetSurfaceCount()==1 && mesh.GetAabb().Size.Y>3.6f && mesh.GetFaces().Length/3<5000,
                $"orchard model {v} loads upright in one surface; triangles={(mesh?.GetFaces().Length ?? 0)/3}");
        }
        var stems = orchard.GetChildren().OfType<MeshInstance3D>().ToList();
        Check(stems.All(t=>Mathf.Abs(t.Scale.Y*t.GetAabb().End.Y-StructureField.ImportedTreeHeight)<0.02f), "orchard models share the same reference height");
        foreach (var t in stems) countByVariant[(int)t.GetMeta("orchard_variant")]++;
        GD.Print($"OWSORCHARD groups red={countByVariant[0]} green={countByVariant[1]} golden={countByVariant[2]} young={countByVariant[3]}");
        Check(countByVariant[0]==1 && countByVariant[1]==1 && countByVariant[2]<=1 && countByVariant[3]>=13 && stems.Count==16
            && stems.All(t=>!Gen10Terrain.WetD(t.GlobalPosition.X+WorldOrigin.X,t.GlobalPosition.Z+WorldOrigin.Z) && t is OrchardTree tree && tree.Left == tree.Total && tree.Total > 0),
            "paired groups and dry ground, with visible fruit on each trunk");
        Vector2 Logical(Node3D o) => new(o.GlobalPosition.X+(float)WorldOrigin.X,o.GlobalPosition.Z+(float)WorldOrigin.Z);
        var centre = Logical(orchard) + (Vector2)orchard.GetMeta("orchard_centre");
        var along = (Vector2)orchard.GetMeta("orchard_along");
        var side = new Vector2(-along.Y, along.X);
        Check(stems.Take(8).All(t => (Logical(t)-centre).Dot(side) < -4.5f) && stems.Skip(8).All(t => (Logical(t)-centre).Dot(side) > 4.5f),
            "red and green groups are on opposite sides off the walking line");
        var before = Logical(orchard);
        Game.Rebase(4200,0);
        Check(Logical(orchard).DistanceTo(before)<0.002f,"orchard stays in place when world origin shifts");
        Game.Rebase(-4200,0);
        async Task View(Vector2 stand, Vector2 target, float y, string name, bool measure)
        {
            p.Position = Local(stand, G(stand) + 1.95f);
            if (measure) await Settle();
            p.Cam.LookAt(Local(target, G(target)+y));
            async Task<string> Sample(bool show)
            {
                foreach (var o in orchards) o.Visible = show;
                for (int i=0;i<6;i++) await Frame();
                var draws = new System.Collections.Generic.List<ulong>(); var tris = new System.Collections.Generic.List<ulong>();
                for (int i=0;i<15;i++)
                {
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    draws.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
                    tris.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
                }
                draws.Sort(); tris.Sort(); return $"draws={draws[7]} tris={tris[7]}";
            }
            if(measure) { var no=await Sample(false); var yes=await Sample(true); GD.Print($"OWSORCHARD RENDER same view off {no}; on {yes}"); }
            for(int i=0;i<5;i++) await Frame();
            using var shot=Game.GetViewport().GetTexture().GetImage(); shot.SavePng(name);
        }
        await View(centre-along*17.5f,centre-along*4f,2.5f,"/downloads/b103-trail-after.png",true);
        var target = (OrchardTree)stems[0];
        var other = (OrchardTree)stems[1];
        var targetLogical = Logical(target);
        var standNear = targetLogical + side*1.83f;
        // Same camera for both captures. Point at the trunk to use the real gather action.
        p.Position = Local(standNear,G(standNear)+1.80f);
        var aim = target.GlobalPosition+Vector3.Up*1.36f;
        p.Cam.LookAt(aim);
        for(int n=0;n<6;n++) await Frame();
        Check(Game.Structs.AimedOrchard(p.Cam,Game.StrikeReach)==target,"gather ray targets the nearby orchard trunk");
        void ShotNow(string name) { using var image=Game.GetViewport().GetTexture().GetImage(); image.SavePng(name); }
        // A wider same-pose view for evidence; restore the trunk aim for every pick.
        async Task FruitShot(string file)
        {
            p.Position = Local(targetLogical+side*3.75f-along*0.9f,G(standNear)+1.95f);
            p.Cam.LookAt(target.GlobalPosition+Vector3.Up*2.10f);
            for(int n=0;n<5;n++) await Frame();
            ShotNow(file);
            p.Position = Local(standNear,G(standNear)+1.80f);
            p.Cam.LookAt(aim);
            for(int n=0;n<3;n++) await Frame();
        }
        await FruitShot("/downloads/b103-harvest-before.png");
        Game.SelectedSlot=0;
        int initial=target.Left, bag=Game.Apples, otherCount=other.Left;
        Game.Chop();
        Check(target.Left==initial-1 && Game.Apples==bag+1 && other.Left==otherCount,"one gather hides one fruit on the aimed tree and adds one apple to the bag only");
        await FruitShot("/downloads/b103-harvest-one-picked.png");
        const string orchardPath="user://probe_orchard_harvest.json";
        bool wrote=WorldSaveManager.Save(Game.CollectSave(),orchardPath);
        var harvestSave=WorldSaveManager.Load(orchardPath); DirAccess.RemoveAbsolute(orchardPath);
        Check(wrote && harvestSave?.orchardApplesPicked?.GetValueOrDefault(target.Key)==1,"save carries the individual tree's picked count");
        Game.Structs.LoadOrchardSave(null);
        Check(target.Left==initial,"an older save leaves the orchard full");
        if (harvestSave != null) Game.ApplySave(harvestSave,true);
        Check(target.Left==initial-1 && Game.Apples==bag+1,"loading restores fruit and bag together");
        p.Position = Local(standNear,G(standNear)+1.80f);
        p.Cam.LookAt(aim);
        await Frame();
        Game.SelectedSlot=0;
        for(int n=0;n<initial;n++) Game.Chop();
        Check(target.Left==0 && Game.Apples==bag+initial && other.Left==otherCount,"empty tree gives nothing and does not touch a neighbour");
        await FruitShot("/downloads/b103-harvest-after.png");
        await TestStump(p);
        GD.Print($"OWSFORDDONE fail={failures}");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
