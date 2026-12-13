using Godot;

namespace OpenWorldSeries;

public partial class OrchardTree : MeshInstance3D
{
    public string Key;
    public int Total { get; private set; }
    public int Left => Fruit?.Multimesh.VisibleInstanceCount ?? 0;
    public MultiMeshInstance3D Fruit { get; private set; }
    public void SetFruit(Mesh mesh, Vector3[] points, Material material, int picked)
    {
        Total = points.Length;
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Total };
        for (int i=0;i<Total;i++) batch.SetInstanceTransform(i,new Transform3D(Basis.Identity, points[i]));
        Fruit = new MultiMeshInstance3D { Name="Fruit", Multimesh=batch, MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd=44f };
        AddChild(Fruit);
        var aim = new Area3D { CollisionLayer = 8, CollisionMask = 0, Monitoring = false };
        aim.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius=0.36f, Height=2.85f }, Position=Vector3.Up*1.425f });
        AddChild(aim);
        Restore(picked);
    }
    public void Restore(int picked)
    {
        if (Fruit != null) Fruit.Multimesh.VisibleInstanceCount = Mathf.Clamp(Total-picked,0,Total);
    }
}
