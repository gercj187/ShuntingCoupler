//FILE:		Locos.cs

using System;
using System.Collections.Generic;
using DV;
using DV.Localization;
using DV.ThingTypes;

namespace ShuntingCoupler
{
	/// <summary>An welchen Loktypen die Rangierkupplung montiert werden darf (Einstellungen, im Multiplayer vom Host).</summary>
	internal static class Locos
	{
		public const string Default = "DH4;DM3;BE2;DM1U;S060";

		public struct Entry
		{
			public string Key, Label;
		}

		// Loks des Spiels: kurzer, fester Schlüssel. Loks aus Mods: Id ihres Fahrzeugtyps.
		private static readonly Dictionary<TrainCarType, string> own = new()
		{
			[TrainCarType.LocoMicroshunter] = "BE2",
			[TrainCarType.LocoShunter] = "DE2",
			[TrainCarType.LocoDiesel] = "DE6",
			[TrainCarType.LocoDH4] = "DH4",
			[TrainCarType.LocoDM3] = "DM3",
			[TrainCarType.LocoDM1U] = "DM1U",
			[TrainCarType.LocoS060] = "S060",
			[TrainCarType.LocoSteamHeavy] = "S282",
		};

		private static readonly List<Entry> list = new();
		private static int typeCount = -1;
		private static string parsed = "";
		private static readonly HashSet<string> allowed = new();

		private static string Key(TrainCarLivery livery) =>
			own.TryGetValue(livery.v1, out string key) ? key : livery.parentType.id;

		/// <summary>Draisine H1-020: zählt im Spiel als Lok, ist hier aber nie erlaubt und steht nicht in der Liste.</summary>
		private static bool IsHandcar(TrainCarLivery livery) =>
			livery.v1 == TrainCarType.HandCar || livery.parentType.id.IndexOf("handcar", StringComparison.OrdinalIgnoreCase) >= 0;

		public static bool IsAllowed(TrainCarLivery livery) => !IsHandcar(livery) && Has(Main.Rules.Locos, Key(livery));

		public static bool Has(string value, string key)
		{
			if (value != parsed)
			{
				parsed = value;
				allowed.Clear();
				foreach (string k in value.Split(';'))
					if (k.Length > 0)
						allowed.Add(k);
			}
			return allowed.Contains(key);
		}

		public static string With(string value, string key, bool on)
		{
			var keys = new List<string>(value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
			keys.Remove(key);
			if (on)
				keys.Add(key);
			return string.Join(";", keys);
		}

		/// <summary>Neue Sprache: Namen der Mod-Loks beim nächsten Öffnen neu holen.</summary>
		public static void Reset() => typeCount = -1;

		/// <summary>Alle Loktypen fürs Menü, neu aufgebaut nur, wenn Fahrzeugtypen dazukommen.</summary>
		public static List<Entry> All()
		{
			var types = DVObjectModel.current != null ? DVObjectModel.current.carTypes : null;
			int count = types != null ? types.Count : 0;
			if (count == typeCount)
				return list;
			typeCount = count;
			list.Clear();
			foreach (string name in own.Values)
				list.Add(new Entry { Key = name, Label = " " + name });
			if (types == null)
				return list;
			foreach (var t in types)
			{
				if (t == null || t.liveries == null || t.liveries.Count == 0 || t.liveries[0] == null || t.kind == null || !CarTypes.IsLocomotive(t.liveries[0]) || own.ContainsKey(t.liveries[0].v1) || IsHandcar(t.liveries[0]))
					continue;
				string label = string.IsNullOrEmpty(t.localizationKey) ? t.id : LocalizationAPI.L(t.localizationKey);
				list.Add(new Entry { Key = t.id, Label = " " + (string.IsNullOrEmpty(label) ? t.id : label) });
			}
			return list;
		}
	}
}
