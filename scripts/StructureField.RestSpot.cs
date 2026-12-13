using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    internal const float RestRadius=1.85f;
    static ArrayMesh _restMesh;
    internal static List<List<Vector2>> RestPaths(Node3D village, List<Vector2> huts)
    {
        var walks=new List<List<Vector2>>();
        foreach(var h in huts)walks.Add(new(){Vector2.Zero,h});
        foreach(var e in village.GetChildren())
            if(e is Node3D n && n.HasMeta("entrance_points"))walks.Add(new(n.GetMeta("entrance_points").AsVector2Array()));
        // The outgoing track lies on this root. Any incoming track follows the same
        // straight tangent beyond the matched entrance, including if it streams later.
        if(village.GetNodeOrNull("Track/Path") is Node3D path)
        {
            var mesh=path.GetChild<MeshInstance3D>(0).Mesh;
            var vertices=mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            foreach(var v in vertices)if(v.X*v.X+v.Z*v.Z<32f*32f)walks.Add(new(){new(v.X,v.Z),new(v.X+.001f,v.Z)});
        }
        return walks;
    }
    internal static bool RestCandidate(Vector2 centre, Vector2 site, ClusterKind kind, List<Vector2> huts, List<List<Vector2>> walks)
    {
        foreach(var h in huts)if(site.DistanceTo(h)<5.85f+RestRadius)return false;
        if(kind==ClusterKind.Yard)
        {
            if(Mathf.Max(Mathf.Abs(site.X),Mathf.Abs(site.Y))<5.19f+RestRadius)return false;
        }
        else if(Mathf.Max(Mathf.Abs(site.X),Mathf.Abs(site.Y))<1.8f+RestRadius)return false;
        foreach(var walk in walks)if(TrackDistance(site,walk)<RestRadius+1.12f)return false;
        float mid=Ground(centre.X+site.X,centre.Y+site.Y);
        for(int z=-4;z<=4;z++)for(int x=-4;x<=4;x++)
        {
            Vector2 local=new Vector2(x,z)*(RestRadius*.25f);
            if(local.LengthSquared()>RestRadius*RestRadius+.01f)continue;
            var pt=centre+site+local;
            if(!DryGround(pt.X,pt.Y)||Mathf.Abs(Ground(pt.X,pt.Y)-mid)>.20f)return false;
        }
        return true;
    }
    void AddRestSpot(Node3D village, Vector2 centre, ClusterKind kind, List<Vector2> huts, ulong key)
    {
        if(huts.Count==0)return;
        var walks=RestPaths(village,huts);
        // Also protect the rim of any incoming road, including ends without a connector.
        var roadDirs=new List<Vector2>();
        int vi=Mathf.FloorToInt(centre.X/ClusterTile),vj=Mathf.FloorToInt(centre.Y/ClusterTile);
        for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
        {
            int i=vi+dx,j=vj+dz;
            if(!TrackPartner(i,j,out int b,out int d,out float ax,out float az,out float bx,out float bz,out float len)||!LaysTrack(i,j,b,d)||len<33f)continue;
            if(dx==0&&dz==0)roadDirs.Add((new Vector2(bx,bz)-centre).Normalized());
            else if(b==vi&&d==vj)roadDirs.Add((new Vector2(ax,az)-centre).Normalized());
        }
        var trunks=new List<Vector2>();
        var localCentre=centre-new Vector2((float)WorldOrigin.X,(float)WorldOrigin.Z);
        int ci=Mathf.FloorToInt(localCentre.X/42f),cj=Mathf.FloorToInt(localCentre.Y/42f);
        var registry=new List<SpawnRegistry.Hit>();
        for(int j=cj-1;j<=cj+1;j++)for(int i=ci-1;i<=ci+1;i++)
        {
            for(int slot=0;slot<9;slot++) if(NewWorldTerrain.TreePosition(i,j,slot,out var p))trunks.Add(p-localCentre);
            registry.Clear();SpawnRegistry.Fill(i,j,registry);
            foreach(var h in registry)if(h.Def.Kind==SpawnKind.AppleTree)trunks.Add(new Vector2(h.X,h.Z)-localCentre);
        }
        var life=village.GetNodeOrNull<Node3D>("Village/VillageLife");
        if(life!=null)foreach(var n in life.GetChildren())
        {
            if(n is VillageWalker walker)walks.Add(new(walker.Route));
            if(n is VillageAnimal animal && animal.SafePatchRadius is float r)
                foreach(float t in new[]{0f,.25f,.5f,.75f})
                    for(int k=0;k<8;k++)
                    { var p=animal.Home+Vector2.Right.Rotated(k*Mathf.Tau/8f)*(t*r); walks.Add(new(){p,p+Vector2.Right*.001f}); }
        }
        Vector2 best=default, face=default; float bestScore=float.MaxValue;
        foreach(var hut in huts)
        {
            var dir=hut.Normalized();var across=new Vector2(-dir.Y,dir.X);
            for(int k=0;k<2;k++)for(int m=0;m<7;m++)for(int n=0;n<7;n++)
            {
                float along=3.2f+m*.9f, offset=3.15f+.55f*n;
                var q=dir*along+across*(k==0?offset:-offset);
                if(roadDirs.Exists(d=>d.Dot(q)>TrackEndGap-1.6f && Mathf.Abs(d.Cross(q))<RestRadius+1.38f))continue;
                if(trunks.Exists(p=>p.DistanceSquaredTo(q)<3.05f*3.05f)||!RestCandidate(centre,q,kind,huts,walks))continue;
                float score=offset+Mathf.Abs(along-5.9f)*.52f+(float)((key>>20)&15UL)*.006f*k;
                if(score>=bestScore)continue;
                bestScore=score;best=q;face=(dir*along-q).Normalized();
            }
        }
        if(bestScore==float.MaxValue)return;
        var root=new Node3D {Name="RestSpot",Position=new(best.X,Ground(centre.X+best.X,centre.Y+best.Y)-.10f,best.Y),
            Rotation=new(0,Mathf.Atan2(face.X,face.Y),0)};
        root.SetMeta("rest_huts",huts.ToArray());root.SetMeta("rest_kind",(int)kind);
        if(_restMesh==null)
        {
            var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
            Color oak=new("a97d50"), dark=new("62432a"), edge=new("855c3b"), stone=new("9f977e");
            Box(st,new(0,.49f,-.19f),new(2.11f,.12f,.48f),oak);
            for(int i=-1;i<=1;i+=2)
            {
                Box(st,new(.82f*i,.27f,-.19f),new(.15f,.54f,.44f),dark);
                Box(st,new(.83f*i,.69f,-.43f),new(.12f,.56f,.12f),edge);
            }
            Box(st,new(0,.89f,-.43f),new(2.05f,.21f,.12f),oak);
            Box(st,new(1.27f,.29f,-.41f),new(.47f,.56f,.47f),edge);
            Box(st,new(1.27f,.57f,-.41f),new(.52f,.075f,.52f),oak);
            Box(st,new(1.27f,.32f,-.17f),new(.43f,.075f,.04f),dark);
            Box(st,new(-1.18f,.11f,.32f),new(.40f,.25f,.43f),stone);
            Box(st,new(-1.25f,.32f,.34f),new(.26f,.22f,.27f),new Color("bb8157"));
            Box(st,new(-1.25f,.43f,.34f),new(.19f,.04f,.19f),dark);
            _restMesh=st.Commit();
        }
        root.AddChild(new MeshInstance3D {Mesh=_restMesh,MaterialOverride=_mat});village.AddChild(root);
    }
}
