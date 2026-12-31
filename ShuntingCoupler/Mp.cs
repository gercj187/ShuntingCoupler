//FILE:		Mp.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityModManagerNet;

namespace ShuntingCoupler
{
	/// <summary>Schnittstelle zur optionalen ShuntingCoupler.Multiplayer.dll – nur einfache Typen.</summary>
	public interface IMpBridge
	{
		void Init(string modId);
		bool IsConnected();
		bool IsHost();
		bool TryGetNetId(TrainCar car, out ushort netId);
		TrainCar? GetCar(ushort netId);
		void SendUnitToServer(UnitWire w);
		void SendUnitToClients(UnitWire w, int exceptPlayer, int onlyPlayer);
		void SendCouple(CoupleWire w);
		void SendRules(int price, bool connectHose, string locos, string shops, int clash, int onlyPlayer);
	}

	public sealed class UnitWire
	{
		public ushort Car;
		public bool Front, Mounted, Lowered, Open;
		/// <summary>Gerade geöffnet (Schalter/Hebel) → entkuppeln.</summary>
		public bool Edge;
		/// <summary>Host → Besitzer: Kupplung geht kaputt (1 = fällt ab, 2 = zerstört), Mounted ist dann false.</summary>
		public byte Break;
	}

	public sealed class CoupleWire
	{
		public ushort Car, OtherCar;
		public bool Front, OtherFront, Couple, Hose;
	}

	/// <summary>Weiche zur Multiplayer-Mod. Ohne sie: normaler Einzelspieler, die Zusatz-DLL wird nie angefasst.</summary>
	public static class Mp
	{
		private const string Dll = "ShuntingCoupler.Multiplayer.dll";
		private static IMpBridge? bridge;
		private static bool tried;

		public static bool Active => bridge != null && bridge.IsConnected();
		public static bool IsClient => bridge != null && bridge.IsConnected() && !bridge.IsHost();
		public static bool IsAuthority => !IsClient;
		private static bool IsHosting => bridge != null && bridge.IsConnected() && bridge.IsHost();

		public static void Init(UnityModManager.ModEntry modEntry)
		{
			if (tried)
				return;
			tried = true;
			var mp = UnityModManager.FindMod("Multiplayer");
			bool available = mp != null && mp.Enabled && mp.Active;
			ModLog.Info("Multiplayer available: " + available);
			if (!available)
				return;
			try
			{
				var asm = Assembly.LoadFrom(Path.Combine(modEntry.Path, Dll));
				asm.GetType("ShuntingCoupler.Multiplayer.Entry", true).GetMethod("Init")!.Invoke(null, null);
				if (bridge == null)
					throw new InvalidOperationException("Multiplayer-DLL hat sich nicht angemeldet");
				bridge.Init(modEntry.Info.Id);
			}
			catch (Exception e)
			{
				bridge = null;
				ModLog.Error("Multiplayer-Anbindung fehlgeschlagen", e);
			}
		}

		public static void Register(IMpBridge impl) => bridge = impl;

		// ---- Senden ----
		/// <summary>true = gesendet oder nicht nötig; false = Fahrzeug noch ohne Netzwerk-ID, später erneut versuchen.</summary>
		public static bool SendUnit(CouplerUnit u, bool mounted, bool edge)
		{
			if (!Active || u.Car == null)
				return true;
			if (!bridge!.TryGetNetId(u.Car, out ushort id))
				return false;
			var w = ToWire(u, id, mounted, edge);
			if (IsHosting)
				bridge.SendUnitToClients(w, -1, -1);
			else
				bridge.SendUnitToServer(w);
			return true;
		}

		private static UnitWire ToWire(CouplerUnit u, ushort id, bool mounted, bool edge) =>
			new() { Car = id, Front = u.Front, Mounted = mounted, Lowered = u.Lowered, Open = u.IsOpen, Edge = edge };

		public static void SendCouple(TrainCar car, bool front, TrainCar other, bool otherFront, bool hose)
		{
			if (IsHosting && bridge!.TryGetNetId(car, out ushort a) && bridge.TryGetNetId(other, out ushort b))
				bridge.SendCouple(new CoupleWire { Car = a, Front = front, OtherCar = b, OtherFront = otherFront, Couple = true, Hose = hose });
		}

		public static void SendUncouple(TrainCar car, bool front)
		{
			if (IsHosting && bridge!.TryGetNetId(car, out ushort a))
				bridge.SendCouple(new CoupleWire { Car = a, Front = front });
		}

		/// <summary>Host: Kupplung eines anderen Spielers geht kaputt, abbauen muss sie ihr Besitzer.</summary>
		public static void SendBreak(CouplerUnit u, int mode)
		{
			if (!IsHosting || u.Car == null || !bridge!.TryGetNetId(u.Car, out ushort id))
				return;
			var w = ToWire(u, id, false, false);
			w.Break = (byte)mode;
			bridge.SendUnitToClients(w, -1, -1);
		}

		public static void SendRules(int onlyPlayer = -1)
		{
			if (!IsHosting)
				return;
			var r = Main.Rules;
			bridge!.SendRules(r.Price, r.ConnectHose, r.Locos, r.Shops, r.Clash, onlyPlayer);
		}

		// ---- Empfangen (Aufruf aus der Multiplayer-DLL) ----
		/// <summary>Host: Spieler hat fertig geladen → Regeln und alle Kupplungen schicken.</summary>
		public static void OnPlayerReady(int player)
		{
			SendRules(player);
			foreach (var u in CouplerUnit.All)
				if (u.Car != null && bridge!.TryGetNetId(u.Car, out ushort id))
					bridge.SendUnitToClients(ToWire(u, id, true, false), -1, player);
		}

		/// <summary>Host: Spieler weg → seine Kupplungen verschwinden (sie gehören zu seinem Inventar).</summary>
		public static void OnPlayerLeft(byte player)
		{
			foreach (var u in new List<CouplerUnit>(CouplerUnit.All))
			{
				if (!u.IsReplica || u.Owner != player || u.Car == null)
					continue;
				if (bridge!.TryGetNetId(u.Car, out ushort id))
					bridge.SendUnitToClients(ToWire(u, id, false, false), player, -1);
				u.DestroyReplica();
			}
		}

		public static void OnUnitFromClient(UnitWire w, byte player)
		{
			Apply(w, player);
			bridge!.SendUnitToClients(w, player, -1);
		}

		public static void OnUnitFromHost(UnitWire w) => Apply(w, 0);

		private static void Apply(UnitWire w, byte owner)
		{
			TrainCar? car = bridge!.GetCar(w.Car);
			if (car == null)
			{
				ModLog.Warning("MP: Fahrzeug " + w.Car + " nicht gefunden");
				return;
			}
			var u = CouplerUnit.Find(car, w.Front);
			if (!w.Mounted)
			{
				if (u != null && u.IsReplica)
					u.DestroyReplica();
				else if (u != null && w.Break != 0 && IsClient)
					u.Break(w.Break);
				return;
			}
			if (u == null)
			{
				u = CouplerUnit.CreateReplica(car, w.Front);
				if (u == null)
					return;
				u.Owner = owner;
				u.Restore(w.Lowered, w.Open);
			}
			u.SetLowered(w.Lowered, false);
			if (w.Edge)
				u.Open(false);
			else
				u.SetOpen(w.Open);
		}

		public static void OnCoupleFromHost(CoupleWire w)
		{
			TrainCar? car = bridge!.GetCar(w.Car);
			if (car == null)
				return;
			Coupler own = w.Front ? car.frontCoupler : car.rearCoupler;
			if (!w.Couple)
			{
				if (own.IsCoupled())
					own.Uncouple(true);
				return;
			}
			TrainCar? other = bridge.GetCar(w.OtherCar);
			if (other != null)
				CouplerUnit.DoCouple(own, w.OtherFront ? other.frontCoupler : other.rearCoupler, w.Hose);
		}

		public static void OnRulesFromHost(int price, bool connectHose, string locos, string shops, int clash)
		{
			Main.HostRules = new Rules { Price = price, ConnectHose = connectHose, Locos = locos ?? "", Shops = shops ?? "", Clash = clash };
			ShopChoice.Apply();
			ShopItem.UpdatePrice();
		}

		/// <summary>Runde beendet: wieder die eigenen Werte, Anzeige-Kopien weg.</summary>
		public static void OnSessionEnded()
		{
			Main.HostRules = null;
			foreach (var u in new List<CouplerUnit>(CouplerUnit.All))
				u.DestroyReplica();
		}
	}
}
