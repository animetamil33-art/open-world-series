using Godot;

namespace OpenWorldSeries;

/// <summary>One harvestable tree: slot id, hp and wood yield. Logic port of the JS game.</summary>
public partial class ResourceGenerator : Node3D
{
    public int Id;
    public const int MaxHp = 8;
    /// <summary>UTC ms when the tree was felled, 0 while standing. Drives regrowth.</summary>
    public long FelledAtMs;
    private int _hp = MaxHp;
    public StaticBody3D SolidTrunk;
    public int Hp
    {
        get => _hp;
        set
        {
            _hp = value;
            if (SolidTrunk != null) SolidTrunk.CollisionLayer = value > 0 ? 1u : 0u;
            if (ImportedVisual) RefreshImportedFelling();
        }
    }
    public MeshInstance3D Stump { get; private set; }
    static ArrayMesh _stumpMesh;

    // Keep the resource root alive so the stump and standing tree share the same stable spot.
    // The streamer still owns the parent's visibility and moves both visuals together on a rebase.
    void RefreshImportedFelling()
    {
        if (Visual != null) Visual.Visible = _hp > 0;
        if (_hp <= 0 && Stump == null && Visual != null)
        {
            float radius = (SolidTrunk?.GetChildOrNull<CollisionShape3D>(0)?.Shape as CylinderShape3D)?.Radius ?? 0.30f;
            float width = Mathf.Clamp(radius / 0.30f, 0.87f, 1.30f);
            float yaw = (float)TerrainNoise.Hash2(Id, 421) * Mathf.Tau;
            Stump = new MeshInstance3D { Name = "Stump", Mesh = _stumpMesh ??= MakeStumpMesh(), Rotation = Vector3.Up * yaw,
                Scale = new Vector3(width,1f,width), MaterialOverride = StructureField.ImportedTreeMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 80f };
            AddChild(Stump);
        }
        if (Stump != null) Stump.Visible = _hp <= 0;
    }

    static ArrayMesh MakeStumpMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        const int Sides = 10;
        Vector3 P(int k, float radius, float height)
        {
            float angle = k * Mathf.Tau / Sides;
            return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            st.SetNormal((c-a).Cross(b-a).Normalized());
            foreach (var p in new[] { a, b, c }) { st.SetColor(color); st.AddVertex(p); }
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        { Tri(a,b,c,color); Tri(a,c,d,color); }
        for (int k = 0; k < Sides; k++)
        {
            int l = (k + 1) % Sides;
            float root(int j) => j % 3 == 0 ? 0.43f : 0.32f;
            var bark = new Color("AC763F").Darkened((k % 3) * 0.13f);
            Quad(P(k,root(k),-0.30f),P(l,root(l),-0.30f),P(l,0.30f,0.14f),P(k,0.30f,0.14f),bark);
            Quad(P(k,0.30f,0.14f),P(l,0.30f,0.14f),P(l,0.265f,0.42f),P(k,0.265f,0.42f),bark);
            Quad(P(k,0.265f,0.42f),P(l,0.265f,0.42f),P(l,0.223f,0.42f),P(k,0.223f,0.42f),new Color("8E592E"));
            Quad(P(k,0.223f,0.42f),P(l,0.223f,0.42f),P(l,0.17f,0.42f),P(k,0.17f,0.42f),new Color("E4AD61"));
            Quad(P(k,0.17f,0.42f),P(l,0.17f,0.42f),P(l,0.146f,0.42f),P(k,0.146f,0.42f),new Color("B77940"));
            Quad(P(k,0.146f,0.42f),P(l,0.146f,0.42f),P(l,0.088f,0.42f),P(k,0.088f,0.42f),new Color("DE9D59"));
            Tri(P(k,0.088f,0.42f),P(l,0.088f,0.42f),Vector3.Up*0.42f,new Color("C78B4D"));
        }
        return st.Commit();
    }

    public float X, Z;
    public float Shake;
    public Node3D Visual;

    public const int WoodPerTree = 3;

    // ---- generator 9: apple fruit (only apple trees from the spawn registry have these) ----
    /// <summary>How many fruit have been taken from this tree, oldest first.</summary>
    public bool ImportedVisual;
    public bool Registry;          // true for spawn-registry assets (apple trees), false for ordinary trees
    public int PickedApples;
    /// <summary>UTC ms when the next fruit comes back, 0 when nothing is regrowing.</summary>
    public long RegrowAtMs;
    /// <summary>The fruit meshes, in a fixed order derived from the tree id, so apple #k is the same
    /// apple after any reload.</summary>
    public System.Collections.Generic.List<MeshInstance3D> Apples;
    public int AppleTotal => Apples?.Count ?? 0;
    public int ApplesLeft => Mathf.Max(0, AppleTotal - PickedApples);

    /// <summary>Show exactly the fruit that has not been picked.</summary>
    public void RefreshApples()
    {
        if (Apples == null) return;
        for (int i = 0; i < Apples.Count; i++)
        {
            var m = Apples[i];
            if (m != null && GodotObject.IsInstanceValid(m)) m.Visible = i >= PickedApples;
        }
    }
}
