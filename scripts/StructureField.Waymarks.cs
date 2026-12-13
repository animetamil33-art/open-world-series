using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;

public partial class StructureField
{
    internal static bool WaymarkClear(Vector2 origin,Vector2 site,ClusterKind kind,List<Vector2> huts,List<List<Vector2>> walks)
    {
        foreach(var h in huts)if(site.DistanceTo(h)<6.37f)return false;
        if(Mathf.Max(Mathf.Abs(site.X),Mathf.Abs(site.Y))<(kind==ClusterKind.Yard?6.08f:2.58f))return false;
        foreach(var w in walks)if(TrackDistance(site,w)<1.92f)return false;
        float g=Ground(origin.X+site.X,origin.Y+site.Y);
        for(int n=0;n<8;n++)
        {
            var q=origin+site+Vector2.Right.Rotated(n*Mathf.Tau/8f)*.47f;
            if(!DryGround(q.X,q.Y)||Mathf.Abs(Ground(q.X,q.Y)-g)>.32f)return false;
        }
        return DryGround(origin.X+site.X,origin.Y+site.Y);
    }
    void AddVillageWaymarks(Node3D village,Vector2 centre,ClusterKind kind,List<Vector2> huts)
    {
        var links=village.GetChildren().OfType<Node3D>().Where(n=>n.HasMeta("entrance_points")).ToList();
        if(links.Count==0)return;
        var paths=RestPaths(village,huts);
        if(village.GetNodeOrNull("RestSpot") is Node3D rest)
        {
            var p=new Vector2(rest.Position.X,rest.Position.Z);
            paths.Add(new(){p,p+Vector2.Right*.001f});
        }
        var trunks=new List<Vector2>();
        var local=centre-new Vector2((float)WorldOrigin.X,(float)WorldOrigin.Z);
        int ci=Mathf.FloorToInt(local.X/42f),cj=Mathf.FloorToInt(local.Y/42f);
        var hits=new List<SpawnRegistry.Hit>();
        for(int j=cj-1;j<=cj+1;j++)for(int i=ci-1;i<=ci+1;i++)
        {
            for(int slot=0;slot<9;slot++) if(NewWorldTerrain.TreePosition(i,j,slot,out var p))trunks.Add(p-local);
            hits.Clear();SpawnRegistry.Fill(i,j,hits);
            foreach(var h in hits)if(h.Def.Kind==SpawnKind.AppleTree)trunks.Add(new Vector2(h.X,h.Z)-local);
        }
        foreach(var link in links)
        {
            var points=link.GetMeta("entrance_points").AsVector2Array();
            Vector2 inward=link.GetMeta("entrance_inward").AsVector2();
            // Protect the next metres of incoming track even if its origin village is not loaded.
            paths.Add(new(){points[0],points[0]-inward*14f});
        }
        foreach(var link in links)
        {
            var points=link.GetMeta("entrance_points").AsVector2Array();
            var post=Vector2.Zero;var axis=Vector2.Zero;
            for(int k=2;k<points.Length-2 && axis==Vector2.Zero;k++)
            {
                var d=(points[k+1]-points[k-1]).Normalized();
                var side=new Vector2(-d.Y,d.X);
                foreach(float distance in new[]{2.25f,-2.25f,2.75f,-2.75f,3.25f,-3.25f})
                {
                    var q=points[k]+side*distance;
                    if(trunks.Exists(w=>w.DistanceSquaredTo(q)<2.05f*2.05f)||!WaymarkClear(centre,q,kind,huts,paths))continue;
                    post=q;axis=d;break;
                }
            }
            if(axis==Vector2.Zero)continue;
            bool neighbour=(bool)link.GetMeta("entrance_connected");
            var mark=BuildVillageWaymark(centre,post,axis,neighbour);
            mark.SetMeta("waymark_hut_dir",axis);mark.SetMeta("waymark_road_dir",neighbour?-axis:Vector2.Zero);
            mark.SetMeta("waymark_route",points);mark.SetMeta("waymark_huts",huts.ToArray());mark.SetMeta("waymark_kind",(int)kind);
            village.AddChild(mark);
            paths.Add(new(){post,post+Vector2.Right*.001f});
        }
    }

    static Node3D BuildVillageWaymark(Vector2 centre,Vector2 post,Vector2 towardHut,bool neighbour)
    {
        var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        Color wood=new("54382c"), board=new("654837"), paint=new("ffe4ab"), rim=new("a48150");
        Box(st,new(0,.79f,0),new(.125f,1.90f,.125f),wood);
        Box(st,new(0,.05f,0),new(.41f,.40f,.38f),new Color("7a7668"));
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Color tint)
        {
            var n=(c-a).Cross(b-a).Normalized();
            foreach(var q in new[]{a,b,c}){st.SetNormal(n);st.SetColor(tint);st.AddVertex(q);}
        }
        void Board(float y,int dir,bool pair)
        {
            Box(st,new(0,y,0),new(1.36f,.43f,.13f),board);
            foreach(int face in new[]{-1,1})
            {
                float z=face*.085f;
                void Flat(float x,float dy,float w,float h,Color c)=>Box(st,new(x,y+dy,z),new(w,h,.012f),c);
                void Face(float ax,float ay,float bx,float by,float cx,float cy,Color c)
                {
                    Vector3 a=new(ax,y+ay,z),b=new(bx,y+by,z),d=new(cx,y+cy,z);
                    if(Mathf.Sign((d-a).Cross(b-a).Z)!=face)(b,d)=(d,b);
                    Triangle(a,b,d,c);
                }
                void House(float x,float width)
                {
                    Flat(x,-.047f,width*.74f,.143f,paint);
                    Face(x-width*.56f,.025f,x+width*.56f,.025f,x,.157f,paint);
                    Flat(x,-.074f,.052f,.094f,board);
                }
                float centreIcon=-dir*.30f;
                if(pair){House(centreIcon-.108f,.166f);House(centreIcon+.108f,.166f);Flat(centreIcon,-.108f,.30f,.025f,rim);}
                else House(centreIcon,.31f);
                Flat(dir*.347f,0,.26f,.058f,paint);
                Face(dir*.415f,-.097f,dir*.600f,0,dir*.415f,.097f,paint);
            }
        }
        Board(1.61f,1,false);
        if(neighbour)Board(1.12f,-1,true);
        var node=new Node3D {Name="VillageWaymark",Position=new(post.X,Ground(centre.X+post.X,centre.Y+post.Y),post.Y),
            Rotation=new(0,Mathf.Atan2(-towardHut.Y,towardHut.X),0)};
        node.AddChild(new MeshInstance3D {Mesh=st.Commit(),MaterialOverride=_mat,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        return node;
    }
}
