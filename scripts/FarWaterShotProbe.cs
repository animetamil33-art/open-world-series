using Godot;
using System;

namespace OpenWorldSeries;

/// <summary>b96 evidence: a river that actually runs off into the distance, shot at phone eye height from the
/// bank, plus how much of the water sheet out past the 4-tile block is above the far shell's ground.</summary>
public partial class FarWaterShotProbe : Node
{
    public Main Game;

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>The far shell draws 21 m cells fanned from the cell centre, so this is the ground it shows.</summary>
    static float ShellH(float x, float z)
    {
        float bx = Mathf.Floor(x / 21f) * 21f, bz = Mathf.Floor(z / 21f) * 21f;
        float h00 = TerrainNoise.HeightAtFar(bx, bz), h10 = TerrainNoise.HeightAtFar(bx + 21f, bz);
        float h11 = TerrainNoise.HeightAtFar(bx + 21f, bz + 21f), h01 = TerrainNoise.HeightAtFar(bx, bz + 21f);
        float cx = bx + 10.5f, cz = bz + 10.5f, hc = TerrainNoise.HeightAtFar(cx, cz);
        float x0 = cx, z0 = cz, h0 = hc, x1, z1, h1, x2, z2, h2;
        if (z < cz) { if (x < cx) { x1 = bx; z1 = bz; h1 = h00; x2 = bx + 21f; z2 = bz; h2 = h10; } else { x1 = bx + 21f; z1 = bz; h1 = h10; x2 = bx + 21f; z2 = bz + 21f; h2 = h11; } }
        else { if (x > cx) { x1 = bx + 21f; z1 = bz + 21f; h1 = h11; x2 = bx; z2 = bz + 21f; h2 = h01; } else { x1 = bx; z1 = bz + 21f; h1 = h01; x2 = bx; z2 = bz; h2 = h00; } }
        float det = (z1 - z2) * (x0 - x2) + (x2 - x1) * (z0 - z2);
        if (Mathf.Abs(det) < 1e-6f) return hc;
        float l0 = ((z1 - z2) * (x - x2) + (x2 - x1) * (z - z2)) / det;
        float l1 = ((z2 - z0) * (x - x2) + (x0 - x2) * (z - z2)) / det;
        float l2 = 1f - l0 - l1;
        return l0 * h0 + l1 * h1 + l2 * h2;
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        p.SetProcess(false);
        await Frames(30);
        Game.GameMinutes = 600; Game.CurrentWorld.clockRunning = false;

        // a stretch of river that keeps running: the longest continuous wet run in each of 16 directions
        Vector2 best = Vector2.Zero, dir = new Vector2(0, 1);
        float bestRun = 0, bestDist = 0, bestScore = -1f, bestDepth = 0;
        for (float dz = -2000; dz <= 2000; dz += 60)
            for (float dx = -2000; dx <= 2000; dx += 60)
            {
                if (!Gen10Terrain.Wet(dx, dz, out double lv0, out double d) || d <= 0.30 || lv0 < 2.0) continue;
                float depth = (float)d;
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.Tau / 16f;
                    var dd = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float run = 0;
                    for (float r = 20; r <= 520; r += 20)
                    {
                        if (!Gen10Terrain.Wet(dx + dd.X * r, dz + dd.Y * r, out _, out _)) break;
                        run = r;
                    }
                    if (run < 300f) continue;
                    float score = run + 40f * depth;
                    if (score > bestScore)
                    {
                        bestScore = score; bestRun = run; bestDepth = depth; best = new Vector2(dx, dz); dir = dd;
                        bestDist = Mathf.Sqrt(dx * dx + dz * dz);
                    }
                }
            }
        GD.Print($"OWSFARSHOT river at=({best.X:F0},{best.Y:F0}) dir=({dir.X:F2},{dir.Y:F2}) wetRun={bestRun:F0}m depth={bestDepth:F2} dist={bestDist:F0}");
        if (bestRun < 100f) { GetTree().Quit(1); return; }

        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        Vector3 Local(float lx, float ly, float lz) => new Vector3(lx - ox, ly, lz - oz);

        var side = new Vector2(-dir.Y, dir.X);
        float off = 0f;
        for (float r = 0; r < 40; r += 0.5f)
            if (!Gen10Terrain.Wet(best.X + side.X * r, best.Y + side.Y * r, out _, out _)) { off = r + 1.5f; break; }
        float px = best.X + side.X * off, pz = best.Y + side.Y * off;
        float eyeY = Gen10Terrain.Height(px, pz) + 1.6f;
        float tx = best.X + dir.X * 170f, tz = best.Y + dir.Y * 170f;

        p.Position = Local(px, eyeY, pz);
        await Frames(4);
        p.Position += new Vector3(0, eyeY - p.Cam.GlobalPosition.Y, 0);
        p.Cam.LookAt(Local(tx, Gen10Terrain.WaterLevel(tx, tz), tz));
        await Frames(4);
        Game.DropSpawnCover();
        for (int i = 0; i < 240; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream != null && stream.Settled && stream.HasCompleteCoverage(new Vector2(p.X, p.Z))) break;
        }
        for (int i = 0; i < 400 && stream != null && stream.FarWaterBusy; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Frames(6);
        p.Position = Local(px, eyeY, pz);
        await Frames(2);
        p.Position += new Vector3(0, eyeY - p.Cam.GlobalPosition.Y, 0);
        p.Cam.LookAt(Local(tx, Gen10Terrain.WaterLevel(tx, tz), tz));
        await Frames(3);
        GD.Print($"OWSFARSHOT camY={p.Cam.GlobalPosition.Y:F2} ground={Gen10Terrain.Height(px, pz):F2} surface={Gen10Terrain.WaterLevel(best.X, best.Y):F2}");

        // how much of the ring's water sheet is above the ground the far shell actually draws
        int ci = Mathf.FloorToInt(p.X / 42f), cj = Mathf.FloorToInt(p.Z / 42f);
        float bx0 = ci * 42f - 168f, bz0 = cj * 42f - 168f;      // the 378 m block, in local coords
        int wet = 0, above = 0; float worstBuried = 0;
        for (float z = bz0 - 336f; z <= bz0 + 714f; z += 4.2f)
            for (float x = bx0 - 336f; x <= bx0 + 714f; x += 4.2f)
            {
                if (x >= bx0 && x < bx0 + 378f && z >= bz0 && z < bz0 + 378f) continue;
                if (!Gen10Terrain.Wet(x + ox, z + oz, out _, out _)) continue;
                wet++;
                float lvl = Gen10Terrain.WaterLevel(x + ox, z + oz);
                float sh = ShellH(x, z);
                if (lvl > sh + 0.02f) above++; else worstBuried = Mathf.Max(worstBuried, sh - lvl);
            }
        GD.Print($"OWSFARSHOT ring waterCells={wet} aboveShellGround={above} buried={(wet - above)} worstBuried={worstBuried:F2}m");
        if (stream != null)
            GD.Print($"OWSFARSHOT farWaterTris={stream.FarWaterTris} present={stream.FarWaterPresent} worstFrameMs={stream.FarWaterBuildMs} totalMs={stream.FarWaterTotalMs} frames={stream.FarWaterFrames}");

        int waterTiles = 0;
        foreach (var n in GetTree().Root.FindChildren("Water_*", "MeshInstance3D", true, false)) waterTiles++;
        GD.Print($"OWSFARSHOT nearWaterTiles={waterTiles}");
        stream?.SetFarWaterVisible(false);
        await Frames(3);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b96-far-before.png");
        stream?.SetFarWaterVisible(true);
        await Frames(3);
        using (var im2 = Game.GetViewport().GetTexture().GetImage()) im2.SavePng("/downloads/b96-far-after.png");
        GD.Print($"OWSFARSHOT camera at ({px:F0},{pz:F0}) looking along ({dir.X:F2},{dir.Y:F2}); old edge is {168f:F0} m from block centre");
        GD.Print("OWSFARSHOT saved");
        GetTree().Quit(0);
    }
}
