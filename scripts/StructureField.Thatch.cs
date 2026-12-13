using Godot;
using System.Collections.Generic;
using System.Linq;

namespace OpenWorldSeries;
public partial class StructureField
{
    internal const int RoofTriangleCap=420;
    static readonly Color[] ThatchColors={new("b79553"),new("ac8c52"),new("ba985d"),new("aa8448")};

    // The side walls share five existing bays. Use only the longest continuous run
    // supported on BOTH sides. Ends are pinned to actual stones, not nominal wall height.
    static void AddHutThatch(SurfaceTool st,List<(Vector3 c,Vector3 s)> boxes,float relief,int tone,bool layered,out int style,out int triangles)
    {
        style=triangles=0;
        var west=boxes.Where(b=>Mathf.IsEqualApprox(b.c.X,-2.6f)&&Mathf.IsEqualApprox(b.s.X,.46f)&&b.s.Z>.9f).OrderBy(b=>b.c.Z).ToArray();
        var east=boxes.Where(b=>Mathf.IsEqualApprox(b.c.X,2.6f)&&Mathf.IsEqualApprox(b.s.X,.46f)&&b.s.Z>.9f).OrderBy(b=>b.c.Z).ToArray();
        var pairs=new List<(float z,float left,float right)>();
        foreach(var a in west) foreach(var b in east)
            if(Mathf.IsEqualApprox(a.c.Z,b.c.Z)) pairs.Add((a.c.Z,a.c.Y+a.s.Y*.5f,b.c.Y+b.s.Y*.5f));
        if(pairs.Count<2)return;
        int first=0,count=1,run=0;
        for(int j=1;j<pairs.Count;j++)
        {
            if(pairs[j].z-pairs[j-1].z>1.1f)run=j;
            if(j-run+1>count){first=run;count=j-run+1;}
        }
        if(count<2)return;
        var nearest=pairs.GetRange(first,count);var end=nearest[^1];var start=nearest[0];
        float top=boxes.Max(b=>b.c.Y+b.s.Y*.5f);
        float eave=Mathf.Max(top+.19f,relief+2.78f);
        if(eave-Mathf.Min(Mathf.Min(start.left,start.right),Mathf.Min(end.left,end.right))>2.6f)return;
        bool broken=count<4;
        float back=Mathf.Max(-2.75f,start.z-(broken?.36f:.60f));
        float front=Mathf.Min(2.66f,end.z+(broken?.34f:.55f)); // no overlap with the exterior lantern
        Color wood=new("654732"), straw=ThatchColors[tone];
        int added=0;
        foreach(var p in new[]{start,end}) foreach(int sign in new[]{-1,1})
        {
            float baseY=sign<0?p.left:p.right;
            Box(st,new(sign*2.6f,(baseY+eave)*.5f,p.z),new(.19f,eave-baseY,.21f),wood);added+=12;
        }
        // Three broad, overlapping straw courses per slope; shallow steps cast a
        // visible lip in profile without transparent cards, textures or a new pass.
        foreach(int side in new[]{-1,1})
        {
            Vector3 P(float t,float z,float lip=0)=>new(side*3.01f*t,eave+1.31f*(1f-t)+lip,z);
            for(int course=0;course<3;course++)
            {
                float a=course/3f,b=(course+1)/3f;
                float Cut(float t)=>broken?-.23f*Mathf.Sin(t*8.4f+side*.65f)-.09f*t:0f;
                float za=front+Cut(a),zb=front+Cut(b);
                var a0=P(a,back,.06f);var a1=P(a,za,.06f);var b0=P(b,back,.13f);var b1=P(b,zb,.13f);
                Color main=straw.Darkened(course%2==0?.035f:.115f);
                if(layered)
                {
                    // Break the eave into differently sized bundles, staggered by row.
                    // Upper edges share the previous course's coordinates so no cracks open.
                    int n=broken?5:7;
                    Vector3 Top(int i,bool lower)
                    {
                        float f=i/(float)n;
                        if(i>0&&i<n)f+=Mathf.Sin(i*6.1f+course*2.3f+side*1.4f)*.28f/n;
                        float z=Mathf.Lerp(back,lower?zb:za,f);
                        float edge=lower?Mathf.Sin(i*2.45f+tone*.86f+course*1.7f+side)*.026f:0f;
                        return P(lower?b:a,z,lower?.13f+edge:.06f);
                    }
                    for(int i=0;i<n;i++)
                    {
                        var aa=Top(i,false);var ab=Top(i+1,false);var ba=Top(i,true);var bb=Top(i+1,true);
                        float shade=.045f+.16f*(.5f+.5f*Mathf.Sin(i*4.83f+course*3.2f+tone*1.2f+side));
                        var color=main.Darkened(shade);
                        Quad(aa,ba,bb,ab,color,Vector3.Up);
                        var p=ba.Lerp(bb,.14f);var q=aa.Lerp(ab,.14f);
                        // A narrow fibre band follows the slope without adding another material.
                        Tri(q+Vector3.Up*.004f,p+Vector3.Up*.004f,aa.Lerp(ab,.24f)+Vector3.Up*.004f,color.Lightened(.105f),Vector3.Up);
                        var da=ba;da.Y=P(b,0,-.055f).Y;var db=bb;db.Y=da.Y;
                        Quad(ba,da,db,bb,color.Darkened(.17f),new Vector3(side,.45f,0));
                    }
                    Quad(P(a,back,-.065f),P(a,za,-.065f),P(b,zb,-.065f),P(b,back,-.065f),straw.Darkened(.34f),Vector3.Down);
                    Quad(a1,Top(n,true),P(b,zb,-.07f),P(a,za,-.07f),straw.Darkened(.21f),Vector3.Back);
                }
                else
                {
                    Quad(a0,b0,b1,a1,main,Vector3.Up);
                    Quad(P(a,back,-.065f),P(a,za,-.065f),P(b,zb,-.065f),P(b,back,-.065f),straw.Darkened(.34f),Vector3.Down);
                    Quad(b0,P(b,back,-.055f),P(b,zb,-.055f),b1,straw.Darkened(.26f),new Vector3(side,.45f,0));
                    Quad(a1,b1,P(b,zb,-.07f),P(a,za,-.07f),straw.Darkened(.21f),Vector3.Back);
                }
                Vector3 TopBack()=>P(b,back,.13f+Mathf.Sin(tone*.86f+course*1.7f+side)*.026f);
                Quad(a0,P(a,back,-.07f),P(b,back,-.07f),layered?TopBack():b0,straw.Darkened(.22f),Vector3.Forward);
            }
        }
        // Exposed end of the last timber truss. Visible from below, with no extra surface.
        foreach(int side in new[]{-1,1})
        {
            float z=broken?end.z+.19f:end.z;
            var a=new Vector3(0,eave+1.22f,z);var b=new Vector3(side*2.88f,eave-.025f,z);
            var d=Vector3.Down*.16f;
            Quad(a,b,b+d,a+d,wood.Lightened(.10f),Vector3.Back);
            Quad(a+Vector3.Forward*.18f,a+d+Vector3.Forward*.18f,b+d+Vector3.Forward*.18f,b+Vector3.Forward*.18f,wood,Vector3.Forward);
            Quad(a+d,b+d,b+d+Vector3.Forward*.18f,a+d+Vector3.Forward*.18f,wood,Vector3.Down);
        }
        style=broken?2:1;triangles=added;
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,Vector3 facing)
        {
            Tri(a,b,c,color,facing);Tri(a,c,d,color,facing);
        }
        void Tri(Vector3 x,Vector3 y,Vector3 z,Color color,Vector3 facing)
        {
                Vector3 n=(z-x).Cross(y-x).Normalized();
                if(n.Dot(facing)<0){(y,z)=(z,y);n=-n;}
                foreach(var v in new[]{x,y,z}){st.SetNormal(n);st.SetColor(color);st.AddVertex(v);}added++;
        }
    }
}
