//FILE:		ShopItem.cs

using System;
using System.Collections.Generic;
using System.Linq;
using custom_item_mod;
using DV;
using DV.Customization;
using DV.Customization.Gadgets;
using DV.Shops;
using HarmonyLib;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>Meldet die Rangierkupplung bei custom_item_mod an (Regal, Kasse, Inventar, Spielstand).</summary>
	internal static class ShopItem
	{
		public const string ItemName = "ShuntingCoupler";
		public const string ModelNode = "Rangierkupplung";
		/// <summary>Mitte des gesenkten Modells = Mittelpunkt des Gegenstands.</summary>
		public static readonly Vector3 ModelCenter = new(0f, -0.25f, 0.42f);

		private static GameObject? hidden;
		private static GameObject? source, shelfSample;
		private static ShuntingCouplerGadget? gadgetPrefab;
		private static Sprite? icon, iconDropped;
		private static CustomItem? item;

		/// <summary>
		/// Bei jedem Laden der Welt neu: custom_item_mod leert seine Liste in GlobalShopController.Awake.
		/// </summary>
		public static void Register()
		{
			if (!CouplerModel.Load(Main.Mod.Path))
				return;
			if (hidden == null)
			{
				hidden = new GameObject("[ShuntingCoupler Prefabs]");
				hidden.SetActive(false);
				UnityEngine.Object.DontDestroyOnLoad(hidden);
				source = MakeItemSource(hidden.transform);
				shelfSample = ShelfFit.MakeSample(hidden.transform);
				gadgetPrefab = MakeGadget(hidden.transform);
				icon = CouplerModel.LoadSprite(Main.Mod.Path, "icon.png");
				iconDropped = CouplerModel.LoadSprite(Main.Mod.Path, "icon_dropped.png");
			}

			var info = new CustomItemInfo
			{
				Name = ItemName,
				Description = "",
				Amount = 8,
				Price = Main.Rules.Price,
				ShelfBounds = new Vector3(0.44f, 0.20f, 0.36f),		// Breite, Tiefe
				PreviewRotation = new Vector3(0f, 120f, 0f),
			};
			item = new CustomItem(info, source, icon, iconDropped, shelfSample);

			// Größe und Platz im Regal bestimmt ShelfFit
			Transform shelf = item.ShopData.shelfItem.transform;
			item.ShopData.shelfItem.height = 0.36f;
			var sample = shelf.Find(shelfSample!.name);
			if (sample != null)
				sample.localPosition = Vector3.zero;

			// custom_item_mod trägt ein Objekt je Kollisionskörper ein, unser Modell also mehrfach. Beim Aufheben und
			// Ablegen würde das Spiel es dann mehrfach umschalten und die Kollision bliebe aus: Es fiele durch den Boden.
			var spec = item.ItemPrefab.GetComponent<DV.CabControls.Spec.Item>();
			spec.colliderGameObjects = spec.colliderGameObjects.Distinct().ToArray();

			var gi = item.ItemPrefab.AddComponent<GadgetItem>();
			gi.gadgetPrefab = gadgetPrefab;
			item.ItemPrefab.AddComponent<CouplerPlacement>();

			ShopChoice.Clear();
			UpdateTexts();
			ItemModsFinder.CustomItems.Add(item);
			ModLog.Info("Im Laden angemeldet: " + item.ItemSpec.itemPrefabName + ", Preis " + info.Price);
		}

		public static void UpdateTexts()
		{
			if (item == null)
				return;
			item.Name = Loc.T("item.name");
			item.Description = Loc.T("item.description");
			RefreshShelves();
		}

		public static bool IsOurs(ScanItemCashRegisterModule module) =>
			item != null && module != null && module.sellingItemSpec == item.ItemSpec;

		public static void UpdatePrice()
		{
			if (item == null || item.ShopData == null)
				return;
			item.ShopData.basePrice = Main.Rules.Price;
			RefreshShelves();
		}

		private static void RefreshShelves()
		{
			if (item == null || item.ItemPrefab == null || !WorldStreamingInit.IsLoaded)
				return;
			foreach (var m in UnityEngine.Object.FindObjectsOfType<ScanItemCashRegisterModule>())
			{
				if (m.sellingItemSpec != item.ItemSpec)
					continue;
				m.Data.pricePerUnit = item.ShopData.basePrice;
				m.UpdateTexts();
			}
		}

		// Gegenstand: starres Modell in Originalgröße (in der Hand verkleinert, siehe CouplerPlacement)
		private static GameObject MakeItemSource(Transform parent)
		{
			var root = new GameObject(ItemName);
			root.transform.SetParent(parent, false);
			var model = CouplerModel.Create(root.transform, false);
			model.name = ModelNode;
			model.transform.localPosition = -ModelCenter;
			var vis = model.AddComponent<CouplerVisual>();
			vis.SetPose(0f, 0f, 0f, 0f);
			vis.SettleHose(Vector3.down * 9.81f);
			vis.KeepHoseMesh();
			UnityEngine.Object.DestroyImmediate(vis);

			var frame = model.AddComponent<BoxCollider>();
			frame.center = new Vector3(0f, -0.31f, 0.06f);
			frame.size = new Vector3(0.36f, 0.74f, 0.24f);
			var shaft = model.AddComponent<BoxCollider>();
			shaft.center = new Vector3(0f, 0f, 0.50f);
			shaft.size = new Vector3(0.24f, 0.24f, 0.70f);
			var mouth = model.AddComponent<BoxCollider>();
			mouth.center = new Vector3(0f, 0f, 0.89f);
			mouth.size = new Vector3(0.34f, 0.38f, 0.10f);
			return root;
		}

		// Montierte Kupplung: volle Größe, hochgeklappt
		private static ShuntingCouplerGadget MakeGadget(Transform parent)
		{
			var root = new GameObject(ItemName + "_Gadget");
			root.transform.SetParent(parent, false);
			var model = CouplerModel.Create(root.transform, true);
			var vis = model.AddComponent<CouplerVisual>();
			vis.SetPose(90f, 0f, 0f, 0f);

			var highlight = new List<MeshFilter>();
			foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
				if (mf.name.EndsWith("_LOD1", StringComparison.Ordinal))
					highlight.Add(mf);

			// Treffer für Werkzeuge: fester Rahmen + beweglicher Schaft
			var frame = model.transform.Find("Rahmen").gameObject.AddComponent<BoxCollider>();
			frame.center = new Vector3(0f, -0.35f, 0.05f);
			frame.size = new Vector3(0.36f, 0.66f, 0.24f);
			var shaft = model.transform.Find("Schaft").gameObject.AddComponent<BoxCollider>();
			shaft.center = new Vector3(0f, -0.02f, 0.56f);
			shaft.size = new Vector3(0.26f, 0.24f, 0.72f);		// oben frei für den Lösehebel

			int layer = (int)Layers.DVLayer.Interactable;
			foreach (var t in root.GetComponentsInChildren<Transform>(true))
				t.gameObject.layer = layer;

			LeverButton.Add(vis);
			root.AddComponent<CouplerUnit>();
			var g = root.AddComponent<ShuntingCouplerGadget>();
			g.removalMethod = GadgetBase.GadgetRemovalMethod.Remover;
			g.requiredMountPoints = 0;
			g.reservationGroupID = "";			// vorn und hinten je eine erlaubt, geprüft in CouplerPlacement
			g.vrIgnoreColliders = Array.Empty<Collider>();
			g.requireSoldering = false;
			g.requirements = new TrainCarCustomization.TrainCarCustomizerBase.TrainCarRequirements
			{
				trainCarPresence = TrainCarCustomization.TrainCarCustomizerBase.CustomizerTrainCarRequirements.RequireTrainCar,
				simPorts = Array.Empty<TrainCarCustomization.TrainCarCustomizerBase.TrainCarRequirements.PortRequirement>(),
			};
			g.boundsCenter = new Vector3(0f, 0.12f, 0.05f);
			g.boundsSize = new Vector3(0.36f, 1.62f, 0.4f);
			g.highlightMeshes = highlight.ToArray();
			return g;
		}
	}

	/// <summary>Nach dem Prefix von custom_item_mod (leert die Liste), vor dessen Postfix (füllt die Regale).</summary>
	[HarmonyPatch(typeof(GlobalShopController), "Awake")]
	internal static class GlobalShopController_Awake_Patch
	{
		[HarmonyPrefix]
		[HarmonyPriority(Priority.Low)]
		private static void Prefix()
		{
			try { ShopItem.Register(); }
			catch (Exception e) { ModLog.Error("Anmeldung im Laden fehlgeschlagen", e); }
		}

		/// <summary>Regale sind gefüllt (Postfix von custom_item_mod) → in den übrigen Läden ausblenden.</summary>
		[HarmonyPostfix]
		[HarmonyPriority(Priority.Last)]
		private static void Postfix()
		{
			try { ShopChoice.Apply(true); }
			catch (Exception e) { ModLog.Error("Auswahl der Läden fehlgeschlagen", e); }
		}
	}
}
