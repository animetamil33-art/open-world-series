using Godot;
using System;
namespace OpenWorldSeries;
/// <summary>Heightfield movement guard. Uphill steep faces block, downhill/tangential escape remains possible.</summary>
public static class TerrainWalk
{
 public const float MaxSlopeDegrees=45;public const float GradientLimit=1f;
 public static Vector2 Limit(Vector2 from,Vector2 to,Func<float,float,float> height)
 {
  var delta=to-from;int steps=Math.Max(1,(int)Math.Ceiling(delta.Length()/.25f));var accepted=from;
  for(int i=1;i<=steps;i++)
  {
   var next=from+delta*((float)i/steps);var mid=(accepted+next)*.5f;
   float h0=height(accepted.X,accepted.Y),h1=height(next.X,next.Y);
   float gx=(height(mid.X+.5f,mid.Y)-height(mid.X-.5f,mid.Y));float gz=(height(mid.X,mid.Y+.5f)-height(mid.X,mid.Y-.5f));
   // Applies in air too: repeated jumps cannot ratchet up a steep face.
   bool steep=gx*gx+gz*gz>GradientLimit*GradientLimit;
   if(h1>h0+.0001f&&steep)break;
   accepted=next;
  }
  return accepted;
 }
}
