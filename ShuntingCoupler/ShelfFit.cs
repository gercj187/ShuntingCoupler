//FILE:		ShelfFit.cs

using System;
using DV.Shops;
using HarmonyLib;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace ShuntingCoupler
{
	/// <summary>
	/// Legt das Muster auf der Seite ins Regal (hochgeklappt, längs), in Originalgröße oder so groß, wie es passt.
	/// Das Spiel selbst kennt nur die Breite, nicht die Höhe der Fächer.
	/// </summary>
	internal static class ShelfFit
	{
		private const string ModelName = "Liegend";
		private const float Width = 1.64f, Height = 0.38f, Depth = 0.387f;		// Originalgröße, Tiefe darf vorn etwas überstehen
		private const float Overhang = 0.12f;									// darf zusammen links und rechts überstehen, wenn das Brett sonst leer ist
		private static readonly float[] scales = { 1f, 0.95f, 0.9f, 0.85f, 0.8f, 0.7f, 0.6f, 0.5f, 0.4f };

		public static GameObject MakeSample(Transform parent)
		{
			var root = new GameObject(ShopItem.ItemName + "_Shelf");
			root.transform.SetParent(parent, false);
			var model = CouplerModel.Create(root.transform, false);
			model.name = ModelName;
			var vis = model.AddComponent<CouplerVisual>();
			vis.SetPose(90f, 0f, 0f, 0f);
			vis.SettleHose(Vector3.left * 9.81f);
			vis.KeepHoseMesh();
			UnityEngine.Object.DestroyImmediate(vis);
			Show(root.transform, 0.27f);
			return root;
		}

		// Regalraum: x = längs, y = hoch, z = 0 vorn, negativ nach hinten.
		// Modell: seine rechte Seite zeigt nach oben, der Schaft längs, der rote Hebel nach vorn.
		private static void Show(Transform sample, float scale)
		{
			Transform m = sample.Find(ModelName);
			m.localScale = Vector3.one * scale;
			m.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.right);
			m.localPosition = new Vector3(-0.1355f, 0.186f, -0.125f) * scale;
		}

		public static bool TryPlace(ShelfPlacer first, ShelfItem item, Random random)
		{
			Transform? sample = item.transform.Find(ShopItem.ItemName + "_Shelf");
			if (sample == null)
				return false;
			var shop = first.GetComponentInParent<ShopShelves>();
			if (shop == null)
				foreach (var s in UnityEngine.Object.FindObjectsOfType<ShopShelves>())
					if (Array.IndexOf(s.shelves, first) >= 0)
						shop = s;
			ShelfPlacer[] placers = shop != null ? shop.shelves : new[] { first };

			foreach (float scale in scales)
				foreach (var placer in placers)
					foreach (var shelf in placer.shelves)
					{
						if (shelf.leftEnd == null || shelf.rightEnd == null || Depth * scale > shelf.depth + 0.02f)
							continue;
						float width = Width * scale;
						if (width > shelf.length && width <= shelf.length + Overhang)
							width = shelf.length - 0.001f;
						if (width > shelf.length || Clearance(shelf, placers) < Height * scale)
							continue;
						if (!shelf.TryGetEmptySpace(width, random, out float2 space))
							continue;

						float depth = Depth * scale, height = Height * scale;
						item.size = new float2(width, depth);
						item.height = height;
						item.transform.position = Vector3.Lerp(shelf.leftEnd.position, shelf.rightEnd.position, Mathf.InverseLerp(0f, shelf.length, (space.x + space.y) / 2f));
						item.transform.rotation = shelf.leftEnd.rotation;
						if (item.TryGetComponent<BoxCollider>(out var box))
						{
							box.center = new Vector3(0f, height * 0.5f, depth * -0.5f);
							box.size = new Vector3(width, height, depth);
						}
						Show(sample, scale);
						ModLog.Info("Regal: liegend, Größe " + (scale * 100f).ToString("0") + " %, Brett " + shelf.length.ToString("0.00") + " m");
						return true;
					}
			ModLog.Warning("Regal: kein passender Platz gefunden");
			return false;
		}

		/// <summary>Freie Höhe über dem Brett: nach den Regaldaten und nach allem, was wirklich darüber hängt.</summary>
		private static float Clearance(ShelfPlacer.ShelfDefinition shelf, ShelfPlacer[] placers)
		{
			Vector3 mid = (shelf.leftEnd.position + shelf.rightEnd.position) * 0.5f;
			float free = 1.2f;		// oberstes Brett
			foreach (var placer in placers)
				foreach (var o in placer.shelves)
				{
					if (o == shelf || o.leftEnd == null || o.rightEnd == null)
						continue;
					Vector3 d = (o.leftEnd.position + o.rightEnd.position) * 0.5f - mid;
					if (d.y > 0.05f && new Vector2(d.x, d.z).magnitude < 0.6f)
						free = Mathf.Min(free, d.y - 0.03f);
				}

			// nicht jedes Brett steht in den Regaldaten
			Vector3 back = -shelf.leftEnd.forward * (shelf.depth * 0.5f);
			for (int i = 1; i <= 5; i++)
			{
				Vector3 from = Vector3.Lerp(shelf.leftEnd.position, shelf.rightEnd.position, i / 6f) + back + Vector3.up * 0.03f;
				foreach (var hit in Physics.RaycastAll(from, Vector3.up, 1.2f, ~0, QueryTriggerInteraction.Ignore))
					if (hit.collider.GetComponentInParent<ShelfItem>() == null)
						free = Mathf.Min(free, hit.distance + 0.03f);
			}
			return free;
		}
	}

	[HarmonyPatch(typeof(ShelfPlacer), nameof(ShelfPlacer.TryPlaceOnAnyShelf))]
	internal static class ShelfPlacer_TryPlaceOnAnyShelf_Patch
	{
		[HarmonyPrefix]
		private static bool Prefix(ShelfPlacer __instance, ShelfItem item, Random random, ref bool __result)
		{
			if (item == null || !item.name.StartsWith(ShopItem.ItemName, StringComparison.Ordinal))
				return true;
			try
			{
				bool sold = ShopChoice.IsSoldAt(ShopChoice.ShopOf(item));
				if (item.gameObject.activeSelf != sold)
					item.gameObject.SetActive(sold);
				if (!sold)
				{
					__result = true;		// gibt es hier nicht: kein Regalplatz
					return false;
				}
				if (!ShelfFit.TryPlace(__instance, item, random))
					return true;		// Vorgabe des Spiels mit der kleinen Größe
				__result = true;
				return false;
			}
			catch (Exception e)
			{
				ModLog.Error("Regalplatz", e);
				return true;
			}
		}

		[HarmonyPostfix]
		private static void Postfix(ShelfPlacer __instance, ShelfItem item, bool __result)
		{
			if (__result && item != null && item.gameObject.activeSelf && item.name.StartsWith(ShopItem.ItemName, StringComparison.Ordinal))
				ShopChoice.OnPlaced(item, __instance);
		}
	}
}
