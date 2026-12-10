using Godot;

namespace OpenWorldSeries;

/// <summary>b87 evidence: finds the nearest ruined hut to spawn, checks it is placed deterministically,
/// sits on the ground and is not in water, then stands the player in front of it and shoots it.</summary>
public partial class StructureProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSSTRUCT {(ok ? "PASS" : "FAIL")} {what}"); }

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
        await Settle();

        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;
        // the player stands in LOCAL space; ruins are indexed in LOGICAL space, so add the origin back
        float plx = p.Position.X + ox, plz = p.Position.Z + oz;
        int ci = Mathf.FloorToInt(plx / StructureField.Tile), cj = Mathf.FloorToInt(plz / StructureField.Tile);
        float bestD = 1e9f; int bi = ci, bj = cj; float bx = 0, bz = 0, by = 0; bool found = false;
        int count = 0, noRuin = 0, wet = 0, low = 0, steep = 0;
        for (int j = cj - 4; j <= cj + 4; j++)
            for (int i = ci - 4; i <= ci + 4; i++)
            {
                bool ok = StructureField.Spot(i, j, out float lx, out float lz, out float baseY, out _, out StructureField.SpotWhy why);
                switch (why)
                {
                    case StructureField.SpotWhy.NoRuin: noRuin++; break;
                    case StructureField.SpotWhy.Wet: wet++; break;
                    case StructureField.SpotWhy.BelowWater: low++; break;
                    case StructureField.SpotWhy.TooSteep: steep++; break;
                }
                if (!ok) continue;
                count++;
                float d = new Vector2(lx - plx, lz - plz).LengthSquared();
                if (d < bestD) { bestD = d; bi = i; bj = j; bx = lx; bz = lz; by = baseY; found = true; }
            }
        GD.Print($"OWSSTRUCT origin=({ox:F0},{oz:F0}) playerLogical=({plx:F0},{plz:F0}) ground={Gen10Terrain.HeightD(plx, plz):F1}");
        GD.Print($"OWSSTRUCT squares=81 empty={noRuin} wet={wet} low={low} steep={steep} ruins={count} nearest=({bx:F0},{bz:F0}) distance={(found ? Mathf.Sqrt(bestD) : -1):F0}");
        Check(found, "at least one ruin within 4 squares of spawn");

        // the same seed and square must give the same place every time
        StructureField.Spot(bi, bj, out float lx2, out float lz2, out float by2, out _);
        Check(lx2 == bx && lz2 == bz && by2 == by, "the same square gives the same ruin every time");

        // it must sit on the ground: the base is at the lowest ground point under the footprint, and the
        // walls rise past the highest one
        float lo = Gen10Terrain.HeightD(bx, bz), hi = lo;
        for (int k = 0; k < 4; k++)
        {
            float sx = bx + (k == 0 ? 3.5f : k == 1 ? -3.5f : 0f);
            float sz = bz + (k == 2 ? 3.5f : k == 3 ? -3.5f : 0f);
            float gg = Gen10Terrain.HeightD(sx, sz);
            if (gg < lo) lo = gg;
            if (gg > hi) hi = gg;
        }
        Check(by <= lo + 0.01f && by >= lo - 1.0f, $"the ruin base meets the lowest ground (base {by:F2}, low ground {lo:F2})");
        Check(by + 2.6f > hi, $"the walls rise above the highest ground (top {by + 2.6f:F2}, high ground {hi:F2})");
        Check(!Gen10Terrain.WetD(bx, bz), "the ruin is not in water");
        Check(by > WorldSettings.WaterY + 0.5f, "the ruin is above the sea");

        // stand back from it and shoot
        float ang = 2.15f;   // the sun sits over -X/+Z, so stand on that side to see the lit walls
        float cx = bx + Mathf.Cos(ang) * 14f, cz = bz + Mathf.Sin(ang) * 14f;
        p.Position = new Vector3(cx - ox, Gen10Terrain.HeightD(cx, cz) + 2.0f, cz - oz);
        p.Cam.LookAt(new Vector3(bx - ox, by + 1.4f, bz - oz));
        await Settle();
        await Frames(12);

        int built = 0;
        foreach (var c in Game.Structs.GetChildren())
            if (c is Node3D n && Mathf.Abs(n.Position.X - (bx - ox)) < 0.5f && Mathf.Abs(n.Position.Z - (bz - oz)) < 0.5f) built++;
        Check(built == 1, $"exactly one ruin node stands at that spot (found {built})");
        GD.Print($"OWSSTRUCT live ruins={Game.Structs.GetChildCount()} player=({p.Position.X:F0},{p.Position.Y:F1},{p.Position.Z:F0})");

        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b87-ruin.png");

        // and a wider shot, to show the ruin sitting in the landscape
        cx = bx + Mathf.Cos(ang + 0.5f) * 34f; cz = bz + Mathf.Sin(ang + 0.5f) * 34f;
        p.Position = new Vector3(cx - ox, Gen10Terrain.HeightD(cx, cz) + 7.5f, cz - oz);
        p.Cam.LookAt(new Vector3(bx - ox, by + 1.0f, bz - oz));
        await Settle();
        await Frames(10);
        using (var im2 = Game.GetViewport().GetTexture().GetImage()) im2.SavePng("/downloads/b87-ruin-wide.png");
        GD.Print("OWSSTRUCT shots saved");
        GD.Print($"OWSSTRUCTDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
