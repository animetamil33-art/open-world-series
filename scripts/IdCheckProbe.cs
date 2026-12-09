using Godot;

namespace OpenWorldSeries;

/// <summary>Fast check with no rendering: are streamed tree ids and positions the same function of the
/// LOGICAL chunk at a different floating origin? If they are not, a tree comes back with a new id
/// after a rebase, which would bring a felled tree back standing.</summary>
public partial class IdCheckProbe : Node
{
    public Main Game;
    public override void _Ready()
    {
        WorldSeedManager.SetWorld(7, 9);
        int badId = 0, badPos = 0, checkedSlots = 0;
        for (int ci = 60; ci < 90; ci += 3)
        for (int cj = 20; cj < 50; cj += 3)
        for (int slot = 0; slot < 9; slot++)
        {
            WorldOrigin.Set(0, 0);
            int id0 = NewWorldTerrain.TreeId(ci, cj, slot);
            bool has0 = NewWorldTerrain.TreePosition(ci, cj, slot, out var p0);
            // same LOGICAL chunk, one rebase step east: local chunk index moves by -100
            WorldOrigin.Set(4200, 0);
            int id1 = NewWorldTerrain.TreeId(ci - 100, cj, slot);
            bool has1 = NewWorldTerrain.TreePosition(ci - 100, cj, slot, out var p1);
            WorldOrigin.Set(0, 0);
            checkedSlots++;
            if (id0 != id1) { if (badId < 3) GD.Print($"OWSID MISMATCH id chunk=({ci},{cj}) slot={slot} origin0={id0} origin4200={id1}"); badId++; }
            // p1 is local to the shifted origin: shift it back to compare with the origin-0 position
            if (has0 != has1 || (p0 - (p1 + new Vector2(4200f, 0f))).Length() > 0.001f)
            { if (badPos < 3) GD.Print($"OWSID MISMATCH pos chunk=({ci},{cj}) slot={slot} origin0={p0} shifted={p1 + new Vector2(4200f, 0f)} has={has0}/{has1}"); badPos++; }
        }
        // Name the mechanism for one known mismatch: same LOGICAL point, two origins.
        foreach (var probe in new[] { (2544.9722f, 847.907f), (2541.459f, 859.98883f) })
        {
            WorldOrigin.Set(0, 0);
            float h0 = TerrainNoise.HeightAtFar(probe.Item1, probe.Item2);
            var b0 = BiomeGenerator.BiomeAt(probe.Item1, probe.Item2, h0, 0.2f);
            double d0 = NewWorldTerrain.TreeDensity(probe.Item1, probe.Item2, h0);
            WorldOrigin.Set(4200, 0);
            float h1 = TerrainNoise.HeightAtFar(probe.Item1 - 4200f, probe.Item2);
            var b1 = BiomeGenerator.BiomeAt(probe.Item1 - 4200f, probe.Item2, h1, 0.2f);
            double d1 = NewWorldTerrain.TreeDensity(probe.Item1 - 4200f, probe.Item2, h1);
            WorldOrigin.Set(0, 0);
            GD.Print($"OWSID point=({probe.Item1:F1},{probe.Item2:F1}) h0={h0:F3} h1={h1:F3} biome0={b0} biome1={b1} density0={d0:F3} density1={d1:F3}");
        }
        GD.Print($"OWSID checked={checkedSlots} idMismatches={badId} posMismatches={badPos}");
        GD.Print(badId == 0 && badPos == 0 ? "OWSID PASS" : "OWSID FAIL");
        GD.Print("OWSIDDONE");
        GetTree().Quit();
    }
}
