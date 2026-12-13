using Godot;
namespace OpenWorldSeries;

/// <summary>Counts trees the generator actually places within a radius of a seed's spawn, per difficulty.</summary>
public partial class DensityProbe : Node
{
    public Main Game;
    static float G(Vector2 w) => Gen10Terrain.HeightD(w.X, w.Y);

    public override void _Ready()
    {
        var entry = new WorldStore.WorldEntry { id = "probe-density", name = "probe", seed = 424242, generator = 10, mode = "survival" };
        WorldSeedManager.SetWorld(entry.seed, entry.generator);
        WorldOrigin.Reset();
        WorldSpawnManager.ChooseFor(entry);
        var sp3 = WorldSpawnManager.SpawnPoint;
        var spawn = new Vector2(-96f, -2842f);   // seed 424242 spawn from the create-world runs
        GD.Print($"OWSDENSITY spawn=({spawn.X:F1},{spawn.Y:F1})");
        foreach (var (name, factor) in new[] { ("normal", 1.0f), ("easy@1.6", 1.6f), ("easy@2.2", 2.2f), ("easy@3.0", 3.0f), ("hard@0.55", 0.55f), ("hard@0.35", 0.35f), ("hard@0.25", 0.25f) })
        {
            WorldRules.TreeDensityFactor = factor;
            int t20 = 0, t40 = 0;
            int ci0 = (int)Mathf.Floor((spawn.X - 60f) / 42f), ci1 = (int)Mathf.Floor((spawn.X + 60f) / 42f);
            int cj0 = (int)Mathf.Floor((spawn.Y - 60f) / 42f), cj1 = (int)Mathf.Floor((spawn.Y + 60f) / 42f);
            for (int i = ci0; i <= ci1; i++)
                for (int j = cj0; j <= cj1; j++)
                    for (int slot = 0; slot < 9; slot++)
                    {
                        if (!NewWorldTerrain.TreePosition(i, j, slot, out var p)) continue;
                        float d = (p - spawn).Length();
                        if (d <= 20f) t20++;
                        if (d <= 40f) t40++;
                    }
            GD.Print($"OWSDENSITY difficulty={name} factor={factor} trees20={t20} trees40={t40}");
        }
        WorldRules.TreeDensityFactor = 1f;
        GetTree().Quit(0);
    }
}
