using Godot;
namespace OpenWorldSeries;
/// <summary>Noninteractive bevel, soft cyan edge bloom and fine surface grain.</summary>
public partial class SatchelFinish:Control
{
 public override void _Ready(){MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);Resized+=QueueRedraw;}
 public override void _Draw(){float w=Size.X,h=Size.Y;
 for(int y=4;y<Mathf.Min(h/2,42);y+=2){float a=.075f*(1-y/Mathf.Min(h/2,42));DrawLine(new Vector2(13,y),new Vector2(w-13,y),new Color(.35f,.95f,1,a),2,true);}
 DrawLine(new Vector2(14,5),new Vector2(w-14,5),new Color(.55f,1,1,.36f),1,true);DrawLine(new Vector2(14,h-5),new Vector2(w-14,h-5),new Color(0,.02f,.06f,.5f),2,true);
 }
}
