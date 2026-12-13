namespace OpenWorldSeries;
/// <summary>Rules for the systems this exploration demo actually implements.</summary>
public static class WorldRules
{
 public static int CraftCost(WorldStore.WorldEntry w)=>w.mode=="creative"?0:w.difficulty=="easy"?3:w.difficulty=="hard"?8:5;
 public static int ChopDamage(WorldStore.WorldEntry w)=>w.mode=="creative"?99:w.difficulty=="easy"?2:1;
 public const int AxeBonus=2;
 /// <summary>Difficulty scales tree placement only; terrain, spawn and saves are untouched. Normal is exactly 1 so existing worlds keep their trees.</summary>
 public static float TreeDensityFactor = 1f;
 public static float TreeFactorFor(WorldStore.WorldEntry w)=>w.mode=="creative"||w.difficulty=="normal"?1f:w.difficulty=="easy"?3.0f:w.difficulty=="hard"?0.35f:1f;
 public static int AxeCost(WorldStore.WorldEntry w)=>w.mode=="creative"?0:3;
 public static int AxeStoneCost(WorldStore.WorldEntry w)=>w.mode=="creative"?0:2;
 /// <summary>Wood from one hit. Random each time. The axe gives clearly more per hit and needs fewer hits.</summary>
 public static int HandWood(System.Random r)=>r.Next(1,4);
 public static int AxeWood(System.Random r)=>r.Next(6,10);
 public const int HandHurt=3,HurtFloor=5,MaxHealth=100;
 public static int WoodYield(WorldStore.WorldEntry w)=>w.difficulty=="hard"&&w.mode!="creative"?2:3;
}
