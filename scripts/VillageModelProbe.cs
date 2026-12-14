using Godot;
using System.Linq;
using System.Threading.Tasks;

namespace OpenWorldSeries;

/// <summary>b138: look at his nine village models at 1:1 before wiring them into villages, and print where each
/// door, flag, bucket and set of blades sits in its own model, so the doorway and the collision come from the file.</summary>
public partial class VillageModelProbe : Node
{
    public Main Game;
    int errors, passes;
    async Task F() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    void Check(bool pass, string fact) { if (pass) passes++; else errors++; GD.Print($"OWSVB {(pass ? "PASS" : "FAIL")} {fact}"); }
    static bool Has(string a) => System.Array.IndexOf(OS.GetCmdlineUserArgs(), a) >= 0;

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game); Game.DropSpawnCover();
        var p = Game.PlayerNode; p.SetProcess(false); p.SetPhysicsProcess(false);
        var st = Game.Streamer;
        for (int i = 0; i < 220; i++) { await F(); if (i > 40 && st.Settled && st.HasCompleteCoverage(new(p.Position.X, p.Position.Z))) break; }
        Game.DropSpawnCover();
        for (int i = 0; i < 6; i++) await F();

        var root = new Node3D { Name = "ModelRow" };
        AddChild(root);
        var centre = p.Position;
        for (int i = 0; i < VillageBuildings.All.Length; i++)
        {
            string file = VillageBuildings.All[i];
            float gx = centre.X + (i % 3 - 1) * 13f;
            float gz = centre.Z - 16f - (i / 3) * 13f;
            var holder = new Node3D { Name = file, Position = new Vector3(gx, TerrainNoise.HeightAtFar(gx, gz), gz) };
            root.AddChild(holder);
            var node = VillageBuildings.Build(file, out var info);
            holder.AddChild(node);
            Check(info.Ok, $"{file}: meshes={info.Meshes} size=({info.Size.X:F2},{info.Size.Y:F2},{info.Size.Z:F2})m base={info.Min.Y:F2}m anims=[{string.Join(",", info.Animations)}]");
            foreach (var part in new[] { "Door", "Flag", "Bucket", "Blades" })
            {
                var n = node.FindChild(part, true, false) as Node3D;
                if (n == null) continue;
                var local = n.GlobalPosition - holder.GlobalPosition;
                GD.Print($"OWSVB INFO {file} {part} at model space ({local.X:F2},{local.Y:F2},{local.Z:F2})");
            }
            var solid = node.GetNodeOrNull<StaticBody3D>("Solid");
            GD.Print($"OWSVB INFO {file} collision shapes={solid?.GetChildCount() ?? 0}");
        }
        if (Has("--owsshot"))
        {
            for (int i = 0; i < 10; i++) await F();
            var eye = new Vector3(centre.X, 0, centre.Z - 1f);
            p.Position = new Vector3(eye.X, TerrainNoise.HeightAtFar(eye.X, eye.Z) + 17f, eye.Z);
            for (int i = 0; i < 8; i++) await F();
            p.Cam.LookAt(new Vector3(centre.X, TerrainNoise.HeightAtFar(centre.X, centre.Z - 22f) + 2f, centre.Z - 22f));
            for (int i = 0; i < 10; i++) await F();
            using var img = GetViewport().GetTexture().GetImage();
            img.SavePng("/downloads/b138-models.png");
            GD.Print("OWSVB SHOT models");
        }
        GD.Print($"OWSVB SUMMARY passes={passes} errors={errors}");
        GetTree().Quit(errors == 0 ? 0 : 1);
    }
}
