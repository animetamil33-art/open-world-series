using Godot;

namespace OpenWorldSeries;

/// <summary>b85 evidence: a house built beside a generator-10 river must stand on the carved bank, not on
/// the uncut terrain that used to be there. Prints both heights at the same cell and shoots the result.</summary>
public partial class BuildGroundProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSBG {(ok ? "PASS" : "FAIL")} {what}"); }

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

        float lx = p.X, lz = p.Z, wx = 0, wz = 0; bool got = false;
        for (float r = 0; r <= 400 && !got; r += 8)
            for (float a = 0; a < Mathf.Tau; a += Mathf.Pi / 16f)
            {
                float cx = lx + Mathf.Cos(a) * r, cz = lz + Mathf.Sin(a) * r;
                if (Gen10Terrain.Wet(cx, cz, out _, out double d) && d > 0.8) { wx = cx; wz = cz; got = true; break; }
            }
        Check(got, "found a river to build beside");
        if (!got) { GD.Print($"OWSBGDONE pass={pass} fail={fail}"); GetTree().Quit(1); return; }
        GD.Print($"OWSBG river at=({wx:F0},{wz:F0}) depth={Gen10Terrain.Signed(wx, wz):F2}");

        float dx = lx - wx, dz = lz - wz; float len = Mathf.Sqrt(dx * dx + dz * dz);
        if (len < 1f) { dx = 1f; dz = 0f; len = 1f; }
        dx /= len; dz /= len;
        float bx = wx, bz = wz, bankLvl = 0f; bool found = false;
        for (float r = 0; r < 140; r += 1f)
        {
            float x = wx + dx * r, z = wz + dz * r;
            bool wet = Gen10Terrain.Wet(x, z, out double lvl, out _);
            if (!wet && Gen10Terrain.Height(x, z) > lvl + 0.5) { bx = x; bz = z; bankLvl = (float)lvl; found = true; break; }
        }
        Check(found, "found dry ground above the water beside it");

        float ox = (float)WorldOrigin.X, oz = (float)WorldOrigin.Z;

        // 1. over the river: the piece follows the carved bed like everything else, and TerrainNoise's
        // far height must agree with the carved height, which is what makes that automatic
        int wix = (int)Mathf.Floor((wx - ox) / BuildSystem.Cell), wiz = (int)Mathf.Floor((wz - oz) / BuildSystem.Cell);
        var overWater = BuildSystem.Place(BuildSystem.Floor, wix, wiz, 0);
        float bedHere = Gen10Terrain.Height(wx, wz), farHere = TerrainNoise.HeightAtFar(wx - ox, wz - oz);
        GD.Print($"OWSBG over water cell=({wix},{wiz}) floorY={overWater.pos.Y:F2} carved={bedHere:F2} far={farHere:F2}");
        Check(Mathf.Abs(bedHere - farHere) < 0.02f, "the far-terrain height already equals the carved height at generator 10");
        Check(Mathf.Abs(overWater.pos.Y - bedHere) < 0.30f, "a floor over the river follows the carved bed");

        // 2. on the dry bank: the floor base sits on the carved ground
        int ix = (int)Mathf.Floor((bx - ox) / BuildSystem.Cell), iz = (int)Mathf.Floor((bz - oz) / BuildSystem.Cell);
        float carvedTop = -1e9f, farTop = -1e9f;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 4; j++)
            {
                float lxl = ix * BuildSystem.Cell + i * .75f, lzl = iz * BuildSystem.Cell + j * .75f;
                carvedTop = Mathf.Max(carvedTop, Gen10Terrain.Height(lxl, lzl));
                farTop = Mathf.Max(farTop, TerrainNoise.HeightAtFar(lxl, lzl));
            }
        var fp = BuildSystem.Place(BuildSystem.Floor, ix, iz, 0);
        GD.Print($"OWSBG bank cell=({ix},{iz}) floorY={fp.pos.Y:F2} carvedTop={carvedTop:F2} farTop={farTop:F2}");
        Check(Mathf.Abs(fp.pos.Y - carvedTop) < 0.30f, "the bank floor base follows the carved ground");
        Check(Mathf.Abs(carvedTop - farTop) < 0.02f, "and the two heights agree, so nothing was standing on old terrain");

        Game.CurrentWorld.mode = "survival";
        Game.Build.Reset(null);
        Game.Wood = 200; Game.Stick = 120;
        string e1 = Game.Build.TryPlace(BuildSystem.Floor, ix, iz, 0);
        string e2 = Game.Build.TryPlace(BuildSystem.Wall, ix, iz, 0);
        Check(e1 == null && e2 == null, $"floor and wall placed on the bank ({e1 ?? "ok"} / {e2 ?? "ok"})");
        float bx2 = ix * BuildSystem.Cell + 1.5f + ox, bz2 = iz * BuildSystem.Cell + 1.5f + oz;

        // shot: three-quarter view of the house on the bank
        float cx2 = bx2 + dx * 10f, cz2 = bz2 + dz * 10f;
        p.Position = new Vector3(cx2 - ox, Gen10Terrain.Height(cx2, cz2) + 6f, cz2 - oz);
        p.Cam.LookAt(new Vector3(bx2 - ox, carvedTop + 1.0f, bz2 - oz));
        await Frames(45);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b85-house.png");
        GD.Print("OWSBG shot saved");
        GD.Print($"OWSBGDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
