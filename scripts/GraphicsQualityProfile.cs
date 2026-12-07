namespace OpenWorldSeries;

/// <summary>
/// Phase 6: one measurable rendering profile per quality level.
/// Every existing Low/Medium/High/Ultra menu option maps to exactly one
/// profile; ApplySettings applies the whole profile atomically, so each
/// level is a complete, documented set of values rather than scattered
/// per-call constants. Profiles never touch gameplay state, world
/// generation or saves.
///
/// FoliageDensity is the deterministic share of decorative props (bushes,
/// rocks, logs) that is shown; LodDistance is their visibility range.
/// Trees are gameplay resources and are never density- or LOD-gated.
/// Grass LOD is its density (the island-wide MultiMesh is one draw call,
/// so a distance range cannot cull it per-tuft).
/// </summary>
public readonly record struct GraphicsQualityProfile(
    float RenderScale,
    bool ShadowEnabled,
    float ShadowDistance,
    int ShadowSize,
    float FoliageDensity,
    float GrassDensity,
    int WaterQuality,      // 0 flat, 1 broad waves, 2 full ripples
    bool TreeSway,
    float SwayDistance,
    float FogDensityScale, // multiplies BaseFogDensity
    float LodDistance)
{
    public const float BaseFogDensity = 0.0022f; // Phase 5 tuned value

    // Low favors frame rate: shadows off, coarse water, denser fog masks
    // the short 45 m prop range. Balanced default stays High.
    public static readonly GraphicsQualityProfile Low =
        new(0.55f, false, 0f, 1024, 0.5f, 0.35f, 1, false, 45f, 1.3f, 45f);
    public static readonly GraphicsQualityProfile Medium =
        new(0.7f, true, 90f, 2048, 0.7f, 0.6f, 2, false, 45f, 1.15f, 75f);
    public static readonly GraphicsQualityProfile High =
        new(0.85f, true, 140f, 2048, 0.85f, 0.85f, 2, true, 45f, 1.0f, 110f);
    public static readonly GraphicsQualityProfile Ultra =
        new(1.0f, true, 220f, 4096, 1.0f, 1.0f, 2, true, 60f, 0.9f, 170f);

    public static GraphicsQualityProfile For(string quality) => quality switch
    {
        "low" => Low,
        "medium" => Medium,
        "ultra" => Ultra,
        _ => High,
    };
}
