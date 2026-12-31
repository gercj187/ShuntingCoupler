//FILE:		Main.cs

using System;
using System.Reflection;
using HarmonyLib;
using UnityModManagerNet;

namespace ShuntingCoupler
{
	public static class Main
	{
		public static UnityModManager.ModEntry Mod = null!;
		public static ShuntingCouplerSettings Local = new();

		/// <summary>Vorgaben des Hosts (nur im Speicher, nur während der Multiplayer-Runde).</summary>
		public static Rules? HostRules;

		private static readonly Rules ownRules = new();
		private static Harmony? harmony;

		/// <summary>Gültige Regeln: beim Client die des Hosts, sonst die eigenen.</summary>
		public static Rules Rules
		{
			get
			{
				if (HostRules != null)
					return HostRules;
				ownRules.Price = Local.price;
				ownRules.ConnectHose = Local.connectHose;
				ownRules.Locos = Local.locos;
				ownRules.Shops = Local.shops;
				ownRules.Clash = Local.clash;
				return ownRules;
			}
		}

		public static bool Load(UnityModManager.ModEntry modEntry)
		{
			Mod = modEntry;
			Local = UnityModManager.ModSettings.Load<ShuntingCouplerSettings>(modEntry) ?? new ShuntingCouplerSettings();
			Local.Upgrade();
			ModLog.Init();
			ModLog.Info("Version " + modEntry.Info.Version);

			Loc.Init(modEntry.Path);
			UiText.Build();
			Loc.LanguageChanged += UiText.Build;
			Loc.LanguageChanged += ShopItem.UpdateTexts;
			Loc.LanguageChanged += Locos.Reset;

			modEntry.OnGUI = SettingsGui.Draw;
			modEntry.OnSaveGUI = e => Local.Save(e);
			modEntry.OnLateUpdate += LateInit;
			modEntry.OnUnload = Unload;

			try
			{
				harmony = new Harmony(modEntry.Info.Id);
				harmony.PatchAll(Assembly.GetExecutingAssembly());		// genau einmal
			}
			catch (Exception e)
			{
				ModLog.Error("Harmony-Patches fehlgeschlagen", e);
				return false;
			}
			return true;
		}

		/// <summary>Multiplayer erst, wenn alle Mods geladen sind.</summary>
		private static void LateInit(UnityModManager.ModEntry modEntry, float dt)
		{
			modEntry.OnLateUpdate -= LateInit;
			Mp.Init(modEntry);
		}

		private static bool Unload(UnityModManager.ModEntry modEntry)
		{
			Loc.LanguageChanged -= UiText.Build;
			Loc.LanguageChanged -= ShopItem.UpdateTexts;
			Loc.LanguageChanged -= Locos.Reset;
			Loc.Shutdown();
			harmony?.UnpatchAll(modEntry.Info.Id);
			return true;
		}

		/// <summary>Einstellung geändert (Host/Einzelspieler) oder Vorgabe vom Host eingetroffen.</summary>
		public static void RulesChanged()
		{
			ShopChoice.Apply();
			ShopItem.UpdatePrice();
			Mp.SendRules();
		}
	}
}
