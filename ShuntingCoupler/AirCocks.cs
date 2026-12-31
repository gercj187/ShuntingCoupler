//FILE:		AirCocks.cs

using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ShuntingCoupler
{
	/// <summary>
	/// "Bremsschlauch beim Kuppeln verbinden" aus: Beim Kuppeln bleiben Schlauch und Hähne unberührt, beim Trennen
	/// schließt nur der Hahn der eigenen Lok. Das Spiel öffnet bzw. schließt sonst immer beide Seiten.
	/// Umgeleitet werden die Aufrufe selbst: nachträglich zurückstellen gäbe Zischen und im Multiplayer falsche Meldungen.
	/// </summary>
	internal static class AirCocks
	{
		/// <summary>Gerade kuppelt eine Rangierkupplung ohne Schlauch.</summary>
		public static bool CouplingWithoutHose;

		/// <summary>Gerade wird getrennt: Hahn dieses Fahrzeugs bleibt, wie er ist.</summary>
		public static Coupler? Keep;

		public static void SetCock(Coupler coupler, bool open)
		{
			if (CouplingWithoutHose || (Keep != null && Keep == coupler))
				return;
			coupler.IsCockOpen = open;
		}

		public static void ConnectHose(Coupler coupler, Coupler other, bool playAudio)
		{
			if (!CouplingWithoutHose)
				coupler.ConnectAirHose(other, playAudio);
		}

		/// <summary>Fahrzeug, das an einer gesenkten Rangierkupplung hängt. null = normale Kupplung oder Option an.</summary>
		public static Coupler? VehicleAt(Coupler c)
		{
			Coupler other = c.coupledTo;
			if (other == null || c.train == null || other.train == null || Main.Rules.ConnectHose)
				return null;
			if (CouplerUnit.Find(c.train, c.isFrontCoupler)?.Holding == true)
				return other;
			return CouplerUnit.Find(other.train, other.isFrontCoupler)?.Holding == true ? c : null;
		}

		public static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> code, string where, int expected)
		{
			MethodInfo cock = AccessTools.PropertySetter(typeof(Coupler), nameof(Coupler.IsCockOpen));
			MethodInfo hose = AccessTools.Method(typeof(Coupler), nameof(Coupler.ConnectAirHose));
			MethodInfo newCock = AccessTools.Method(typeof(AirCocks), nameof(SetCock));
			MethodInfo newHose = AccessTools.Method(typeof(AirCocks), nameof(ConnectHose));
			int found = 0;
			foreach (var i in code)
			{
				bool isCock = i.Calls(cock);
				if (isCock || i.Calls(hose))
				{
					i.opcode = OpCodes.Call;
					i.operand = isCock ? newCock : newHose;
					found++;
				}
				yield return i;
			}
			if (found != expected)
				ModLog.Warning("Bremshähne: " + where + " hat " + found + " statt " + expected + " Stellen (neue Spielversion?)");
		}
	}

	[HarmonyPatch(typeof(Coupler), nameof(Coupler.CoupleTo))]
	internal static class Coupler_CoupleTo_Air_Patch
	{
		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) => AirCocks.Redirect(code, "CoupleTo", 3);
	}

	[HarmonyPatch(typeof(Coupler), nameof(Coupler.Uncouple))]
	internal static class Coupler_Uncouple_Air_Patch
	{
		[HarmonyPrefix]
		private static void Prefix(Coupler __instance, bool calledOnOtherCoupler)
		{
			if (!calledOnOtherCoupler)		// der zweite Aufruf für die Gegenseite läuft innerhalb des ersten
				AirCocks.Keep = AirCocks.VehicleAt(__instance);
		}

		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) => AirCocks.Redirect(code, "Uncouple", 1);

		[HarmonyFinalizer]
		private static void Finalizer(bool calledOnOtherCoupler)
		{
			if (!calledOnOtherCoupler)
				AirCocks.Keep = null;
		}
	}
}
