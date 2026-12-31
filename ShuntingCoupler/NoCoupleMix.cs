//FILE:		NoCoupleMix.cs

using HarmonyLib;

namespace ShuntingCoupler
{
	/// <summary>
	/// Rangierkupplung gegen Rangierkupplung wird nie gekuppelt, auch nicht über HUD, Fernsteuerung oder andere Mods.
	/// Sind beide hochgeklappt, geht die normale Schraubenkupplung wie gewohnt.
	/// </summary>
	[HarmonyPatch(typeof(Coupler), nameof(Coupler.CoupleTo))]
	internal static class Coupler_CoupleTo_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(Coupler __instance, Coupler other, ref TrainCar? __result)
		{
			if (CouplerUnit.All.Count < 2 || other == null || __instance.train == null || other.train == null)
				return true;
			var a = CouplerUnit.Find(__instance.train, __instance.isFrontCoupler);
			var b = CouplerUnit.Find(other.train, other.isFrontCoupler);
			if (a == null || b == null || (!a.Lowered && !b.Lowered))
				return true;
			__result = null;
			return false;
		}
	}
}
