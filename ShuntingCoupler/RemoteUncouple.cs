//FILE:		RemoteUncouple.cs

using DV;
using DV.CabControls;
using DV.RemoteControls;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace ShuntingCoupler
{
	/// <summary>
	/// Funkfernsteuerung: Ist das Kuppeln per Fernsteuerung in den Schwierigkeitseinstellungen aus, löst der
	/// Entkuppel-Knopf trotzdem die Rangierkupplung der verbundenen Lok. Andere Kupplungen im Zug sind nicht wählbar.
	/// Ist die Option an, entkuppelt die Fernsteuerung wie im Spiel.
	/// Der Kuppel-Knopf hebt und senkt bei solchen Loks immer die Rangierkupplung, unabhängig von der Option.
	/// </summary>
	internal static class RemoteUncouple
	{
		/// <summary>Nur bei abgeschalteter Spieloption und nur für Loks mit Rangierkupplung.</summary>
		public static bool Applies(LocomotiveRemoteController remote) =>
			!Globals.G.GameParams.CouplingViaRemoteControllerAllowed && HasCoupler(remote);

		/// <summary>Die verbundene Lok hat mindestens eine Rangierkupplung.</summary>
		public static bool HasCoupler(LocomotiveRemoteController remote) =>
			remote.pairedLocomotive is RemoteControllerModule module && module != null && module.car != null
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

		/// <summary>
		/// Kuppel-Knopf: klappt die Rangierkupplung der Lok hoch bzw. runter. Hat die Lok zwei, gehen alle freien gemeinsam
		/// in dieselbe Stellung. Ist keine frei, kommt der Warnton der Fernsteuerung.
		/// </summary>
		public static void Fold(LocomotiveRemoteController remote)
		{
			// Transmit prüft Strom und Funkverbindung
			remote.Transmit(loco =>
			{
				if (loco is not RemoteControllerModule module || module == null || module.car == null)
					return;
				CouplerUnit? front = Free(module.car, true), rear = Free(module.car, false);
				if (front == null && rear == null)
				{
					ModLog.Info("Fernsteuerung: Rangierkupplung ist gekuppelt, keine Bewegung");
					Warn(remote);
					return;
				}
				bool lower = !(front != null && front.Lowered || rear != null && rear.Lowered);
				ModLog.Info("Fernsteuerung: Rangierkupplung " + (lower ? "senken" : "heben"));
				front?.SetLowered(lower, true);
				rear?.SetLowered(lower, true);
			});
		}

		/// <summary>Rangierkupplung an diesem Ende, an der gerade nichts gekuppelt ist.</summary>
		private static CouplerUnit? Free(TrainCar car, bool front)
		{
			var unit = CouplerUnit.Find(car, front);
			return unit != null && unit.Coupler != null && !unit.Coupler.IsCoupled() ? unit : null;
		}

		/// <summary>Derselbe Ton wie bei einer ungültigen Verbindung.</summary>
		private static void Warn(LocomotiveRemoteController remote)
		{
			if (remote.invalidPairingAudio != null)
				NAudio.Play(remote.invalidPairingAudio, remote.transform.position, 1f, 1f, 0f, 1f, 10f, default(AudioSourceCurves), (AudioMixerGroup?)null, remote.transform);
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

	[HarmonyPatch(typeof(LocomotiveRemoteController), "OnCoupleButtonPressed")]
	internal static class Remote_CoupleButton_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(LocomotiveRemoteController __instance)
		{
			if (!RemoteUncouple.HasCoupler(__instance))
				return true;
			RemoteUncouple.Fold(__instance);
			return false;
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
