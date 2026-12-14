using Godot;
using System;
using System.Collections.Generic;

namespace OpenWorldSeries;

public partial class StructureField
{
    internal static bool LifeClear(Vector2 centre, Vector2 p, ClusterKind kind, List<Vector2> huts, float margin, bool yardInside=false)
    {
        if(!DryGround(centre.X+p.X, centre.Y+p.Y))return false;
        float square=Mathf.Max(Mathf.Abs(p.X),Mathf.Abs(p.Y));
        if(kind==ClusterKind.Yard ? yardInside ? square+margin>=4.82f : square<5.2f+margin : square<1.66f+margin) return false;
        // b139: his buildings are 1.35x bigger, so the clear radius around each hut grows with them
        float hutClear=5.6f*VillageBuildings.BuildScale+margin;
        foreach(var h in huts)if(p.DistanceSquaredTo(h)<hutClear*hutClear)return false;
        return true;
    }

    Node3D VillageLife(Vector2 centre, ClusterKind kind, List<Vector2> huts, ulong key, Vector2? stall = null)
    {
        var root=new Node3D {Name="VillageLife"};
        root.SetMeta("life_kind",(int)kind); root.SetMeta("life_huts",huts.ToArray());
        // Each short loop is on its own patch. Check the exact straight segments that
        // the walker traverses, then fall back to a shorter loop if one would clip.
        bool CheckEdge(Vector2 a,Vector2 b,float margin,bool inside=false)
        {
            int n=Mathf.Max(1,Mathf.CeilToInt(a.DistanceTo(b)/0.31f));
            float old=Ground(centre.X+a.X,centre.Y+a.Y);
            for(int i=0;i<=n;i++)
            {
                var p=a.Lerp(b,i/(float)n); var w=centre+p;
                float y=Ground(w.X,w.Y);
                if(!LifeClear(centre,p,kind,huts,margin,inside) || Mathf.Abs(y-old)>0.20f) return false;
                if(Gen10Terrain.WetD(w.X+margin,w.Y)||Gen10Terrain.WetD(w.X-margin,w.Y)
                    ||Gen10Terrain.WetD(w.X,w.Y+margin)||Gen10Terrain.WetD(w.X,w.Y-margin))return false;
                old=y;
            }
            return true;
        }
        var actors=new List<Vector2>();
        var anchors=new List<Vector2>();
        if(huts.Count>0)foreach(var h in huts) anchors.Add(h.Normalized()*Mathf.Max(3.3f,h.Length()-6.9f));
        for(int i=0;i<24;i++)
        {
            var d=Vector2.Right.Rotated(i*2.39996f+(key&255UL)/255f*Mathf.Tau);
            anchors.Add(d*(6.8f+(i%4)*1.15f));
        }
        var player = GetTree().Root.FindChild("Player",true,false) as Player;
        var longLoops=new List<(Vector2 Anchor,Vector2[] Route)>();
        // Try to join two hut path approaches around the centre, never through the fixture.
        for(int ia=0;ia<huts.Count;ia++)for(int ib=ia+1;ib<huts.Count;ib++)
        {
            var u=huts[ia].Normalized(); var v=huts[ib].Normalized();
            var a=u*(huts[ia].Length()-6.22f);var b=v*(huts[ib].Length()-6.22f);
            var mid=(u+v).Normalized(); if(mid.LengthSquared()<.9f)continue;
            foreach(float r in new[]{3.9f,6.9f,8.1f})
            {
                var m=mid*r;var m2=mid*(r-.8f);
                var cand=new[]{a,m,b,m2}; bool ok=true;
                for(int j=0;j<cand.Length&&ok;j++)ok=CheckEdge(cand[j],cand[(j+1)%cand.Length],.46f);
                if(ok){longLoops.Add((m,cand));break;}
            }
        }
        var usedRoles=new List<int>();
        for(int i=0;i<3;i++)
        {
            Vector2[] route=null;
            foreach(var option in longLoops)
            {
                if(actors.Exists(p=>p.DistanceSquaredTo(option.Anchor)<4.5f*4.5f))continue;
                route=option.Route;actors.Add(option.Anchor);break;
            }
            foreach(var a in anchors)
            {
                if(route!=null)break;
                if(actors.Exists(p=>p.DistanceSquaredTo(a)<3.4f*3.4f))continue;
                Vector2 radial=a.Normalized(), across=new(-radial.Y,radial.X);
                foreach(float span in new[]{3.4f,2.5f,1.35f})
                {
                    var cand=new[]{a-across*span*.5f,a+across*span*.5f,a+across*span*.5f+radial*.90f,a-across*span*.5f+radial*.90f};
                    bool ok=true;
                    for(int n=0;n<cand.Length&&ok;n++)ok=CheckEdge(cand[n],cand[(n+1)%cand.Length],.46f);
                    if(!ok)continue;
                    route=cand;actors.Add(a);break;
                }
                if(route!=null)break;
            }
            if(route==null)continue;
            // b121: three role villagers per village, picked by the village seed so they vary.
            int ri=(int)(Hash(key,i,7777)%8UL);
            while(usedRoles.Contains(ri))ri=(ri+1)%8;
            usedRoles.Add(ri);
            var role=RoleVillager.Roles[ri];
            // b138: the merchant stands at his stall. The last villager of a village that has a stall is the
            // merchant, and his loop is a short square in front of the counter instead of a wander.
            if(stall.HasValue && i==2 && !usedRoles.Contains(System.Array.IndexOf(RoleVillager.Roles,"merchant")))
            {
                ri=System.Array.IndexOf(RoleVillager.Roles,"merchant");
                role="merchant";
                var s=stall.Value;var radial=s.LengthSquared()<.01f?Vector2.Right:s.Normalized();var across=new Vector2(-radial.Y,radial.X);
                route=new[]{s-across*0.85f*VillageBuildings.BuildScale+radial*1.70f*VillageBuildings.BuildScale,s+across*0.85f*VillageBuildings.BuildScale+radial*1.70f*VillageBuildings.BuildScale,s+across*0.85f*VillageBuildings.BuildScale+radial*2.30f*VillageBuildings.BuildScale,s-across*0.85f*VillageBuildings.BuildScale+radial*2.30f*VillageBuildings.BuildScale};   // behind the counter, not inside it
            }
            var built=RoleVillager.Build(role);
            if(built==null)continue;
            var villager=new RoleVillager{Name=$"Role_{role}",Origin=centre,Route=route,Player=player,Role=role,
                ActionName=RoleVillager.ActionFor(role),Anim=built.GetNodeOrNull<AnimationPlayer>("AnimationPlayer")};
            villager.AddChild(built);
            villager.Init(i%route.Length,.55f+.5f*i,1.5f+i*2.2f);
            root.AddChild(villager);
        }

        // Place compact circular patches. The whole patch is checked before points
        // are chosen inside it, so the legacy animal walk never crosses a fence.
        var patchAnchors=new List<Vector2>();
        if(kind==ClusterKind.Yard)patchAnchors.AddRange(new[]{new Vector2(-1.9f,-1.4f),new Vector2(1.8f,.4f),new Vector2(-1.3f,2.6f),new Vector2(2.4f,2.4f),Vector2.Zero});
        foreach(var a in actors)patchAnchors.Add(a+a.Normalized()*2.9f);
        patchAnchors.AddRange(anchors);
        foreach(var a in anchors)patchAnchors.Add(a+a.Normalized()*3f);
        var animals=new List<(Vector2 Pos,float R)>();
        string[] kinds={"Cow","Goat","Hen","Sheep","Rooster"};
        int count=5+(int)((key>>16)&1UL);
        for(int i=0;i<count;i++)
        {
            Vector2 site=default; float chosen=0f;
            foreach(var a in patchAnchors)
            {
                if(actors.Exists(p=>p.DistanceSquaredTo(a)<2f*2f))continue;
                bool inside=kind==ClusterKind.Yard&&Mathf.Max(Mathf.Abs(a.X),Mathf.Abs(a.Y))<4.82f;
                var kk=kinds[i%kinds.Length];
                float body=kk=="Cow"?1.16f:kk=="Goat"?.66f:kk=="Sheep"?.80f:kk=="Rooster"?.42f:.34f;
                float r=kk=="Cow"?1.35f:kk=="Goat"?1.10f:kk=="Sheep"?1.18f:kk=="Rooster"?.74f:.67f;
                if(animals.Exists(p=>p.Pos.DistanceSquaredTo(a)<(p.R+r+body)*(p.R+r+body)))continue;
                bool good=true;
                for(int n=0;n<12&&good;n++)
                    good=CheckEdge(a,a+Vector2.Right.Rotated(n*Mathf.Tau/12)*r,body,inside);
                if(!good)continue;
                site=a;chosen=r;animals.Add((a,r+body));break;
            }
            if(chosen==0)continue;
            var species=kinds[i%kinds.Length];
            string nm=species switch{"Cow"=>"Cow","Goat"=>"Goat","Sheep"=>"Sheep","Rooster"=>"Rooster",_=>$"Hen{i}"};
            var animal=new VillageAnimal {Name=nm,Home=site,
                Position=new Vector3(site.X,0,site.Y),Speed=species=="Cow"?.57f:species=="Goat"?.79f:species=="Sheep"?.55f:species=="Rooster"?.66f:.61f,SafePatchRadius=chosen};
            var model=RoleAnimal.Build(species,((key>>3)&1UL)==1,out var animalAnim);
            var bodyNode=model;
            animal.Anim=animalAnim;animal.Species=species;
            var acts=RoleAnimal.ActionsFor(species);animal.ActionName=acts[(int)(Hash(key,i,917)%(ulong)acts.Length)];
            animal.AddChild(bodyNode);animal.Init(bodyNode,centre,(int)(Hash(key,i,915)&0x7fffffff));root.AddChild(animal);
        }
        return root;
    }

    static ArrayMesh _cowMesh;
    static Node3D CowBody()
    {
        if(_cowMesh==null)
        {
            var st=new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            var white=new Color("e0d8bd"); var patch=new Color("43372f"); var nose=new Color("bb9481"); var horn=new Color("c9b791");
            Box(st,new(0,.83f,0),new(.76f,.59f,1.45f),white);
            Box(st,new(-.379f,.84f,.15f),new(.035f,.31f,.51f),patch);Box(st,new(.38f,.78f,-.27f),new(.032f,.35f,.55f),patch);
            Box(st,new(.19f,1.126f,-.26f),new(.40f,.026f,.49f),patch);
            Box(st,new(0,1.0f,.69f),new(.36f,.41f,.33f),white);
            Box(st,new(0,1.0f,.91f),new(.39f,.30f,.31f),white);
            Box(st,new(0,.91f,1.065f),new(.34f,.17f,.13f),nose);
            foreach(int s in new[]{-1,1})
            {
                Box(st,new(s*.245f,1.10f,.88f),new(.19f,.08f,.13f),patch);
                Box(st,new(s*.14f,1.21f,.83f),new(.061f,.17f,.073f),horn);
                Box(st,new(s*.198f,1.058f,.983f),new(.029f,.06f,.052f),patch);
                foreach(float z in new[]{-.49f,.51f})
                {
                    Box(st,new(s*.25f,.27f,z),new(.14f,.54f,.16f),white);
                    Box(st,new(s*.25f,.055f,z+.023f),new(.17f,.11f,.20f),patch);
                }
            }
            Box(st,new(0,.73f,-.765f),new(.047f,.40f,.055f),patch);
            _cowMesh=st.Commit();
        }
        var root=new Node3D();root.AddChild(new MeshInstance3D {Mesh=_cowMesh,MaterialOverride=_mat});return root;
    }
}
