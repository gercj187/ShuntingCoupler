//FILE:		RemoteUncouple.cs

using DV;
using DV.CabControls;
using DV.RemoteControls;
using HarmonyLib;

namespace ShuntingCoupler
{
	/// <summary>
	/// Funkfernsteuerung: Ist das Kuppeln per Fernsteuerung in den Schwierigkeitseinstellungen aus, löst der
	/// Entkuppel-Knopf trotzdem die Rangierkupplung der verbundenen Lok. Andere Kupplungen im Zug sind nicht wählbar.
	/// Ist die Option an, bleibt alles wie im Spiel.
	/// </summary>
	internal static class RemoteUncouple
	{
		/// <summary>Nur bei abgeschalteter Spieloption und nur für Loks mit Rangierkupplung.</summary>
		public static bool Applies(LocomotiveRemoteController remote) =>
			!Globals.G.GameParams.CouplingViaRemoteControllerAllowed
			&& remote.pairedLocomotive is RemoteControllerModule module && module != null && module.car != null
			&& (CouplerUnit.Find(module.car, true) != null || CouplerUnit.Find(module.car, false) != null);

		/// <summary>Rangierkupplung an einem Ende der verbundenen Lok, die gerade einen Wagen hält.</summary>
		private static CouplerUnit? Holding(ILocomotiveRemoteControl? loco, bool front)
		{
			if (loco is not RemoteControllerModule module || module == null || module.car == null)
				return null;
			var unit = CouplerUnit.Find(module.car, front);
			return unit != null && unit.Holding ? unit : null;
		}

		/// <summary>Anzeige: +1 = vorn, -1 = hinten, 0 = keine Rangierkupplung hält. Drehen wechselt nur zwischen diesen.</summary>
		public static int Select(ILocomotiveRemoteControl? loco, int selected, int delta)
		{
			bool front = Holding(loco, true) != null, rear = Holding(loco, false) != null;
			if (front && rear)
			{
				int now = selected < 0 ? -1 : 1;
				return (delta & 1) != 0 ? -now : now;
			}
			return front ? 1 : rear ? -1 : 0;
		}

		public static void Press(LocomotiveRemoteController remote)
		{
			int selected = Select(remote.pairedLocomotive, remote.selectedCoupler, 0);
			if (selected == 0)
				return;
			// Transmit prüft Strom und Funkverbindung
			remote.Transmit(loco =>
			{
				var unit = Holding(loco, selected > 0);
				if (unit == null)
					return;
				ModLog.Info("Fernsteuerung löst die Rangierkupplung " + (selected > 0 ? "vorn" : "hinten"));
				unit.Open(true);
			});
		}
	}

	[HarmonyPatch(typeof(LocomotiveRemoteController), "OnUncoupleButtonPressed")]
	internal static class Remote_UncoupleButton_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(LocomotiveRemoteController __instance)
		{
			if (!RemoteUncouple.Applies(__instance))
				return true;
			RemoteUncouple.Press(__instance);
			return false;
		}
	}

	[HarmonyPatch(typeof(LocomotiveRemoteController), "OnCouplerSelectorChanged")]
	internal static class Remote_Selector_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(LocomotiveRemoteController __instance, ValueChangedEventArgs args)
		{
			if (!RemoteUncouple.Applies(__instance))
				return true;
			__instance.UpdateCouplerSelection((int)args.delta);
			return false;
		}
	}

	[HarmonyPatch(typeof(LocomotiveRemoteController), "UpdateCouplerSelection")]
	internal static class Remote_Selection_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(LocomotiveRemoteController __instance, int delta)
		{
			if (!RemoteUncouple.Applies(__instance))
				return true;
			__instance.selectedCoupler = RemoteUncouple.Select(__instance.pairedLocomotive, __instance.selectedCoupler, delta);
			__instance.UpdateCouplerDisplay();
			return false;
		}
	}
}
