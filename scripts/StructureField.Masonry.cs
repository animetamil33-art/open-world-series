using Godot;

namespace OpenWorldSeries;
public partial class StructureField
{
    static void MasonryBlock(SurfaceTool st,Vector3 c,Vector3 size,Color baseStone,Color? upper,ulong key)
    {
        // Back face, wall tops and the outside bounds match the original box.
        // Painted stone planes sit within that box and leave broad dark joints.
        var grout=new Color("746853");
        Box(st,c,size,grout,Basis.Identity,upper);
        float bottom=c.Y-size.Y*.5f, top=c.Y+size.Y*.5f;
        for(int axis=0;axis<2;axis++)for(int sign=-1;sign<=1;sign+=2)
        {
            // Long faces get staggered joints. Narrow ends get single returns.
            float width=axis==0?size.X:size.Z;
            Vector3 normal=axis==0?new(0,0,sign):new(sign,0,0);
            Vector3 Pos(float w,float y)=>axis==0?new(c.X+w,y,c.Z+sign*(size.Z*.5f+.0003f)):new(c.X+sign*(size.X*.5f+.0003f),y,c.Z+w);
            int low=(int)Mathf.Floor(bottom/.43f), high=(int)Mathf.Ceil(top/.43f);
            for(int row=low;row<high;row++)
            {
                float y0=Mathf.Max(bottom,row*.43f+.029f),y1=Mathf.Min(top,(row+1)*.43f-.029f);
                if(y1-y0<.045f)continue;
                float mid=width*((row&1)==0?-.16f:.15f);
                int n=width>.7f?2:1;
                for(int i=0;i<n;i++)
                {
                    float u0=(i==0?-width*.5f:mid)+.024f,u1=(i==n-1?width*.5f:mid)-.024f;
                    ulong seed=Hash(key,(row+22)*3+i,axis*2+sign);
                    Color col=new Color((row&1)==0?"bdb59e":"a79b82").Lerp(baseStone,.16f).Darkened((seed&7UL)*.015f);
                    if(axis==1)col=col.Darkened(.06f);
                    var a=Pos(u0,y0);var b=Pos(u1,y0);var d=Pos(u0,y1);var e=Pos(u1,y1);
                    Tri(a,b,e);Tri(a,e,d);
                    void Tri(Vector3 x,Vector3 y,Vector3 z)
                    {
                        if((z-x).Cross(y-x).Dot(normal)<0)(y,z)=(z,y);
                        foreach(var v in new[]{x,y,z}){st.SetNormal(normal);st.SetColor(col);st.AddVertex(v);}
                    }
                }
            }
        }
    }
}
