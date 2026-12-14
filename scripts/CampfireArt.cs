using Godot;

namespace OpenWorldSeries;

/// <summary>b136: the campfire is his model now. The stone ring, the ash disc, the embers, the four logs and the
/// shader-driven flame are all gone; this builds his campfire.glb, plays its Burn animation and returns the handle
/// the dye uses to retint the flames. Visual only: no collision, no gameplay state.</summary>
public static class CampfireArt
{
    /// <summary>Size of the model as it loaded, for the probe and the report.</summary>
    public static HeroModels.Info LastInfo;

    public static CampfireGlow Build(Node3D parent)
    {
        var glow = new CampfireGlow { Name = "CampfireGlow" };
        var model = HeroModels.Spawn(parent, "campfire", out var info, new[] { "Flame", "Spark" }, glow.Materials);
        LastInfo = info;
        if (info.Ok) HeroModels.Ground(model, info);
        HeroModels.Loop(info, "Burn");
        parent.AddChild(glow);
        GD.Print($"OWSHERO FIRE size=({info.Size.X:F2},{info.Size.Y:F2},{info.Size.Z:F2})m burning={(info.Anim?.IsPlaying() ?? false)}");
        return glow;
    }
}
