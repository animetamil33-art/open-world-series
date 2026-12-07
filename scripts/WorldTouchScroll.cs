using Godot;
namespace OpenWorldSeries;
/// <summary>Finger drags scroll even when they start on a world button. Taps still select.</summary>
public partial class WorldTouchScroll:ScrollContainer
{
 public System.Func<Vector2,bool> BlockGesture;
 private int _finger=-1;private Vector2 _start;private double _startScroll;private bool _drag;
 public override void _Input(InputEvent e)
 {
  if(!IsVisibleInTree()){_finger=-1;_drag=false;return;}
  if(e is InputEventScreenTouch t)
  {
   if(t.Pressed&&_finger<0&&GetGlobalRect().HasPoint(t.Position)&&!(BlockGesture?.Invoke(t.Position)??false)){_finger=t.Index;_start=t.Position;_startScroll=ScrollVertical;_drag=false;}
   else if(!t.Pressed&&t.Index==_finger)
   {
    if(_drag){ClearPressed(this);GetViewport().SetInputAsHandled();}
    _finger=-1;_drag=false;
   }
  }
  else if(e is InputEventScreenDrag d&&d.Index==_finger)
  {
   if(!_drag&&d.Position.DistanceTo(_start)>12){_drag=true;ClearPressed(this);}
   if(_drag){ScrollVertical=(int)(_startScroll+_start.Y-d.Position.Y);GetViewport().SetInputAsHandled();}
  }
 }
 private static void ClearPressed(Node n){foreach(var c in n.GetChildren()){if(c is BaseButton b)b.SetPressedNoSignal(false);ClearPressed(c);}}
}
