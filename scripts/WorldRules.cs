namespace OpenWorldSeries;
/// <summary>Rules for the systems this exploration demo actually implements.</summary>
public static class WorldRules
{
 public static int CraftCost(WorldStore.WorldEntry w)=>w.mode=="creative"?0:w.difficulty=="easy"?3:w.difficulty=="hard"?8:5;
 public static int ChopDamage(WorldStore.WorldEntry w)=>w.mode=="creative"?3:w.difficulty=="easy"?2:1;
 public const int AxeBonus=1;
 public static int AxeCost(WorldStore.WorldEntry w)=>w.mode=="creative"?0:3;
 public static int WoodYield(WorldStore.WorldEntry w)=>w.difficulty=="hard"&&w.mode!="creative"?2:3;
}
