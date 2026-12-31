//FILE:		ShopChoice.cs

using System;
using System.Collections.Generic;
using DV.Shops;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// In welchen Läden es die Rangierkupplung gibt (Einstellungen, im Multiplayer vom Host).
	/// Angemeldet ist sie in jedem Laden, damit die Kassen bei allen Spielern gleich aufgebaut sind. Wo es sie nicht gibt,
	/// ist das Muster ausgeblendet und belegt keinen Regalplatz.
	/// </summary>
	internal static class ShopChoice
	{
		public const string Default = "HB";

		// Die Läden selbst haben keine Kennung, daher über ihre Lage in der Welt
		private static readonly (string Key, Vector2 Pos)[] places =
		{
			("HB", new Vector2(13424f, 3614f)),
			("GF", new Vector2(13035f, 11161f)),
			("FF", new Vector2(9530f, 13419f)),
			("MF", new Vector2(2234f, 10835f)),
			("CW", new Vector2(1913f, 5786f)),
		};
		public static readonly string[] Keys = { "HB", "GF", "FF", "MF", "CW" };

		/// <summary>Muster, die schon im Regal liegen, und das Regal dazu (zerstört, sobald der Laden entladen ist).</summary>
		private static readonly Dictionary<ShelfItem, ShelfPlacer> placed = new();

		private static string? applied;

		public static bool Has(string value, string key) => Array.IndexOf(value.Split(';'), key) >= 0;

		private static string KeyOf(Shop shop)
		{
			Vector3 p = shop.transform.position - WorldMover.currentMove;
			string best = "";
			float min = float.MaxValue;
			foreach (var (key, pos) in places)
			{
				float d = (new Vector2(p.x, p.z) - pos).sqrMagnitude;
				if (d >= min)
					continue;
				min = d;
				best = key;
			}
			return best;
		}

		public static bool IsSoldAt(Shop? shop) => shop == null || Has(Main.Rules.Shops, KeyOf(shop));

		/// <summary>Laden eines Musters, auch wenn es ausgeblendet ist (GetComponentInParent übergeht dann alles).</summary>
		public static Shop? ShopOf(ShelfItem item)
		{
			for (Transform t = item.transform; t != null; t = t.parent)
				if (t.TryGetComponent<Shop>(out var shop))
					return shop;
			return null;
		}

		public static void Clear() => placed.Clear();

		public static void OnPlaced(ShelfItem item, ShelfPlacer placer) => placed[item] = placer;

		/// <summary>Nach dem Aufbau der Läden und bei jeder Änderung der Einstellung.</summary>
		public static void Apply(bool force = false)
		{
			if (!force && applied == Main.Rules.Shops)
				return;			// nur Preis o. Ä. geändert
			applied = Main.Rules.Shops;
			var controller = UnityEngine.Object.FindObjectOfType<GlobalShopController>();
			if (controller == null)
				return;
			foreach (Shop shop in controller.globalShopList)
				foreach (var module in shop.scanItemResourceModules)
				{
					if (!ShopItem.IsOurs(module))
						continue;
					bool sold = IsSoldAt(shop);
					if (module.gameObject.activeSelf == sold)
						continue;
					var item = module.GetComponent<ShelfItem>();
					if (!sold && module.GetTotalUnitsInBasket() > 0f)		// aus dem Warenkorb nehmen
					{
						module.ResetData();
						shop.cashRegister.OnUnitsToBuyChanged();
					}
					module.gameObject.SetActive(sold);
					if (sold && !PutOnShelf(controller, shop, item))
						module.gameObject.SetActive(false);
					ModLog.Info("Laden " + KeyOf(shop) + ": " + (module.gameObject.activeSelf ? "im Regal" : "nicht erhältlich"));
				}
		}

		// Laden gerade geladen → sofort einräumen, sonst macht es das Spiel beim Laden des Ladens
		private static bool PutOnShelf(GlobalShopController controller, Shop shop, ShelfItem item)
		{
			if (placed.TryGetValue(item, out var old) && old != null)
				return true;
			foreach (var shelves in UnityEngine.Object.FindObjectsOfType<ShopShelves>())
			{
				if (Nearest(controller, shelves.transform.position) != shop)
					continue;
				var random = shelves.seeds.GetRandom();
				foreach (var placer in shelves.shelves)
					if (placer.TryPlaceOnAnyShelf(item, random))
						return true;
				ModLog.Warning("Laden " + KeyOf(shop) + ": kein freier Platz im Regal, erst nach erneutem Laden des Ladens");
				return false;
			}
			return true;
		}

		private static Shop? Nearest(GlobalShopController controller, Vector3 pos)
		{
			Shop? best = null;
			float min = float.MaxValue;
			foreach (Shop s in controller.globalShopList)
			{
				float d = (s.transform.position - pos).sqrMagnitude;
				if (d < min)
				{
					min = d;
					best = s;
				}
			}
			return best;
		}
	}
}
