using Godot;

namespace OpenWorldSeries;

/// <summary>Evidence for the river report: measures the shoreline the water sheet actually draws against
/// the shoreline the carved bed actually has, counts decoration standing over water, and shoots the same
/// stretch of river so a before and after can be put side by side.</summary>
public partial class RiverBugProbe : Node
{
    public Main Game;

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 200; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        await Frames(6);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        p.SetProcess(false);
        await Frames(20);
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;

        // nearest freshwater above sea level, the same scan the water probe uses
        bool found = false; Vector2 best = Vector2.Zero; float bestDist = 0;
        for (float dz = -2000; dz <= 2000; dz += 80)
            for (float dx = -2000; dx <= 2000; dx += 80)
            {
                float x = dx, z = dz;
                if (!Gen10Terrain.Wet(x, z, out double lv0, out double d) || d <= 0.25 || lv0 < 2.0) continue;
                float dist = Mathf.Sqrt(x * x + z * z);
                if (dist < bestDist || !found) { best = new Vector2(x, z); bestDist = dist; found = true; }
            }
        GD.Print($"OWSBUG river found={found} at=({best.X:F0},{best.Y:F0}) dist={bestDist:F0}");
        if (!found) { GetTree().Quit(1); return; }

        // --- shoreline: where the bed meets the surface, against where the sheet stops ---
        foreach (var dir in new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(0.7071f, 0.7071f) })
        {
            float trueHalf = 0f, drawnHalf = 0f;
            float gap = 0f, deepest = 0f;
            for (float r = 0; r < 90; r += 0.25f)
            {
                float x = best.X + dir.X * r, z = best.Y + dir.Y * r;
                float lvl = Gen10Terrain.WaterLevel(x, z);
                float bed = Gen10Terrain.Height(x, z);
                double sd = Gen10Terrain.Signed(x, z);
                if (lvl - bed > 0f) trueHalf = r;
                if (sd > 0) { drawnHalf = r; gap = r - trueHalf; deepest = lvl - bed; }
                else if (trueHalf > 0f) break;
            }
            GD.Print($"OWSBUG shore dir=({dir.X:F2},{dir.Y:F2}) trueHalf={trueHalf:F1} drawnHalf={drawnHalf:F1} exposedStrip={gap:F1}m");
        }

        // --- water tiles that should exist but were skipped ---
        int tiles = 0, missing = 0;
        int ci = Mathf.FloorToInt(best.X / 42f), cj = Mathf.FloorToInt(best.Y / 42f);
        for (int j = cj - 4; j <= cj + 4; j++)
            for (int i = ci - 4; i <= ci + 4; i++)
            {
                tiles++;
                bool any = Gen10Terrain.AnyWater(i * 42f, j * 42f, i * 42f + 42f, j * 42f + 42f);
                bool has = false;
                for (int b = 0; b <= 8 && !has; b++)
                    for (int a = 0; a <= 8; a++)
                        if (Gen10Terrain.Signed(i * 42f + a * 5.25f, j * 42f + b * 5.25f) > 0) { has = true; break; }
                if (has && !any) missing++;
            }
        GD.Print($"OWSBUG tiles checked={tiles} skippedButWet={missing}");

        // --- the same stretch of river, same pose, for a before and after ---
        float wl = Gen10Terrain.WaterLevel(best.X, best.Y);
        Vector3 Local(float lx, float ly, float lz) => new Vector3(lx - ox, ly, lz - oz);
        p.Position = Local(best.X + 30f, wl + 7f, best.Y + 30f);
        p.Cam.LookAt(Local(best.X, wl, best.Y));
        Game.GameMinutes = 600; Game.CurrentWorld.clockRunning = false;   // 10:00, the light the b86 shot used
        Game.DropSpawnCover();
        // the meadow rebuilds around the camera every half second, so give it time at the new spot
        await Frames(60);
        int groups = 0, insts = 0, over = 0, above = 0;
        float maxLift = 0f;
        void Count(Node n)
        {
            if (n is MultiMeshInstance3D mmi && mmi.Multimesh != null)
            {
                groups++;
                var mm = mmi.Multimesh;
                int cnt = Mathf.Min(mm.InstanceCount, 4000);
                for (int i = 0; i < cnt; i++)
                {
                    var o = mm.GetInstanceTransform(i).Origin;
                    float lx = o.X + ox, lz = o.Z + oz;
                    insts++;
                    if (!Gen10Terrain.WetD(lx, lz)) continue;
                    over++;
                    float lvl = Gen10Terrain.WaterLevel(lx, lz);
                    float lift = o.Y - lvl;
                    if (lift > 0.05f) { above++; if (lift > maxLift) maxLift = lift; }
                }
            }
            foreach (var c in n.GetChildren()) Count(c);
        }
        Count(GetTree().Root);
        GD.Print($"OWSBUG multimeshGroups={groups} instances={insts} overWater={over} aboveSurface={above} maxLift={maxLift:F2}m");
        await Settle();
        await Frames(8);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b95-bank-pose.png");
        // b95: the water body itself - under the surface, then the bank pose again
        float surf = Gen10Terrain.WaterLevel(best.X, best.Y);
        // stand in the middle of the channel, a metre and a half down, looking along it and slightly up
        p.Position = Local(best.X, surf - 1.5f, best.Y);
        await Frames(3);
        // the camera sits at eye height above the player node, so drop the player until the camera itself
        // is a metre and a half under the surface
        p.Position += new Vector3(0, (surf - 1.5f) - p.Cam.GlobalPosition.Y, 0);
        p.Cam.LookAt(Local(best.X + 0.5f, surf + 12f, best.Y + 0.5f));   // straight up at the underside
        await Frames(6);
        using (var imu = Game.GetViewport().GetTexture().GetImage()) imu.SavePng("/downloads/b95-underwater-up.png");
        p.Cam.LookAt(Local(best.X + 40f, surf - 0.9f, best.Y + 40f));     // along the channel, under the surface
        await Frames(6);
        GD.Print($"OWSBUG camY={p.Cam.GlobalPosition.Y:F2} surface={surf:F2}");
        await Settle();
        // the player is a physics body and drifts while the world streams in, so set it again right
        // before the shutter and shoot at once
        p.Position = Local(best.X, surf - 1.5f, best.Y);
        await Frames(2);
        p.Position += new Vector3(0, (surf - 1.5f) - p.Cam.GlobalPosition.Y, 0);
        p.Cam.LookAt(Local(best.X + 40f, surf - 0.9f, best.Y + 40f));
        await Frames(2);
        GD.Print($"OWSBUG underwater flag={Game.Underwater} camY={p.Cam.GlobalPosition.Y:F2} surface={surf:F2}");
        using (var im3 = Game.GetViewport().GetTexture().GetImage()) im3.SavePng("/downloads/b95-underwater.png");

        int wTris = 0, wMeshes = 0;
        foreach (var n in GetTree().Root.FindChildren("Water_*", "MeshInstance3D", true, false))
            if (n is MeshInstance3D wm && wm.Mesh != null && wm.Mesh.GetSurfaceCount() > 0)
            { wMeshes++; wTris += wm.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length / 3; }
        GD.Print($"OWSBUG waterMeshes={wMeshes} waterTriangles={wTris}");

        // second pose: from the water, looking along the far bank, where the jagged row was
        p.Position = Local(best.X - 6f, wl + 1.2f, best.Y - 6f);
        p.Cam.LookAt(Local(best.X + 40f, wl + 0.3f, best.Y + 40f));
        await Settle();
        await Frames(8);
        using (var im2 = Game.GetViewport().GetTexture().GetImage()) im2.SavePng("/downloads/b95-river-bank.png");
        GD.Print("OWSBUG shots saved");
        GetTree().Quit(0);
    }
}
