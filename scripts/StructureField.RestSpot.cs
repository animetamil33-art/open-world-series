using Godot;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    internal const float RestRadius=1.85f;
    static readonly ArrayMesh[] RestMeshes=new ArrayMesh[8];
    internal static int RestDesign(ulong villageKey)=>(int)((villageKey>>36)&7UL);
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
        int design=RestDesign(key);
        root.SetMeta("rest_design",design);
        root.AddChild(new MeshInstance3D {Mesh=RestMesh(design),MaterialOverride=_mat});village.AddChild(root);
    }
    internal static ArrayMesh RestMesh(int design)
    {
        if(RestMeshes[design]!=null)return RestMeshes[design];
        var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        bool swapped=(design&4)!=0;
        float side=swapped?-1f:1f;
        Color wood=new((design&4)==0?"a97d50":"987054"), leg=new("654933"), edge=new("855c3b");
        int family=design&3;
        float width=family==2?1.32f:1.82f;
        // All variants use the original placement and clearance envelope.
        if(family==2)
        {
            Box(st,new(0,.79f,-.17f),new(width,.13f,.66f),wood);
            for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                Box(st,new(x*.51f,.39f,-.17f+z*.235f),new(.14f,.78f,.13f),leg);
            Box(st,new(0,.28f,-.26f),new(1.06f,.13f,.14f),edge);
        }
        else
        {
            Box(st,new(0,.50f,-.16f),new(width,.12f,.50f),wood);
            for(int x=-1;x<=1;x+=2)
            {
                if(family==3)Box(st,new(.65f*x,.25f,-.16f),new(.30f,.53f,.43f),new Color("98917a"));
                else Box(st,new(.70f*x,.26f,-.16f),new(.16f,.54f,.42f),leg);
                if(family==0)Box(st,new(.70f*x,.69f,-.38f),new(.11f,.54f,.11f),edge);
            }
            if(family==0)Box(st,new(0,.87f,-.39f),new(width,.21f,.13f),wood);
        }
        void Rings(float x,float z, float[] levels,float[] radii,Color body,Color rim,Color inside)
        {
            const int count=8;
            for(int j=0;j<levels.Length-1;j++)for(int i=0;i<count;i++)
            {
                Vector3 Ring(int k,int a)
                {
                    float t=a*Mathf.Tau/count;
                    return new(x+Mathf.Cos(t)*radii[k],levels[k],z+Mathf.Sin(t)*radii[k]);
                }
                var a=Ring(j,i);var b=Ring(j,i+1);var c=Ring(j+1,i+1);var d=Ring(j+1,i);
                var color=j>=levels.Length-3?rim:body.Lerp(leg,(i%3)*.07f);
                Triangle(a,b,c,color);Triangle(a,c,d,color);
                if(j==levels.Length-2)Triangle(d,c,new(x,levels[j+1]-.016f,z),inside);
            }
        }
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color color)
        {
            st.SetNormal((c-a).Cross(b-a).Normalized());st.SetColor(color);
            st.AddVertex(a);st.AddVertex(b);st.AddVertex(c);
        }
        void Pot(float x,float z,float size,Color clay)
        {
            Rings(x,z,new[]{0f,.19f*size,.44f*size,.51f*size,.54f*size,.54f*size},
                new[]{.19f*size,.28f*size,.24f*size,.15f*size,.18f*size,.115f*size},clay,clay.Lightened(.08f),new Color("463229"));
        }
        void Crate(float x,float z,float y,float size)
        {
            Box(st,new(x,y+size*.5f,z),new(size,size,size),edge);
            Box(st,new(x,y+size,z),new(size*1.09f,.06f,size*1.07f),wood);
            for(int k=1;k<3;k++)Box(st,new(x,y+size*k/3f,z+size*.505f),new(size*.92f,.032f,.022f),leg);
        }
        var terra=new Color(swapped?"a96551":"b77a59");
        switch(family)
        {
            case 0: Crate(side*1.24f,-.25f,0,.48f);Pot(-side*1.20f,.33f,1f,terra);break;
            case 1: Pot(side*1.23f,-.20f,1.25f,terra);Pot(-side*1.18f,.34f,.84f,new Color("9b694e"));break;
            case 2:
                Rings(side*1.18f,-.21f,new[]{0f,.08f,.52f,.59f,.59f},new[]{.23f,.26f,.32f,.32f,.26f},new Color("a58755"),new Color("7a603c"),new Color("645135"));
                Crate(-side*1.13f,.29f,0,.52f);break;
            default:
                Crate(side*1.19f,-.22f,0,.53f);Crate(side*1.18f,-.25f,.566f,.37f);
                Crate(-side*1.17f,.32f,0,.40f);break;
        }
        return RestMeshes[design]=st.Commit();
    }
}
