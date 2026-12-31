//FILE:		SettingsGui.cs

using System.Reflection;
using UnityEngine;
using UnityModManagerNet;

namespace ShuntingCoupler
{
	/// <summary>Alle Texte der Oberfläche – nur beim Start und bei LanguageChanged gebaut, OnGUI liest nur.</summary>
	internal static class UiText
	{
		public static string Client = "", ClientText = "", Item = "", Function = "", Debug = "", Locos = "", Clash = "", TipClash = "";
		public static string[] ClashOptions = { "", "", "" };
		public static string Shops = "", TipShops = "";
		public static string[] ShopNames = new string[ShopChoice.Keys.Length];
		public static string Price = "", Hose = "", ShowDebug = "", DebugLog = "", OwnLog = "";
		public static string TipHose = "", TipShowDebug = "", TipDebugLog = "", TipOwnLog = "", TipLocos = "";
		public static string HintPlace = "", HintNoLoco = "", HintNotAllowed = "", HintOccupied = "", HintCoupled = "", WiredLift = "", WiredRelease = "", WiredNone = "";

		// Texte mit Live-Werten: nur neu, wenn sich der Wert ändert
		private static int priceKey = int.MinValue;
		private static string priceTip = "";

		public static void Build()
		{
			Client = "<b>" + Loc.T("gui.client") + "</b>";
			ClientText = Loc.T("gui.client.text");
			Item = "<b>" + Loc.T("gui.item") + "</b>";
			Function = "<b>" + Loc.T("gui.function") + "</b>";
			Debug = "<b>" + Loc.T("gui.debug") + "</b>";
			Locos = "<b>" + Loc.T("gui.locos") + "</b>";
			Clash = Loc.T("gui.clash");
			ClashOptions = new[] { Loc.T("gui.clash.none"), Loc.T("gui.clash.fall"), Loc.T("gui.clash.destroy") };
			TipClash = Tip("gui.clash", "tip.clash");
			Price = Loc.T("gui.price");
			Shops = Loc.T("gui.shops");
			TipShops = Tip("gui.shops", "tip.shops");
			ShopNames = new[] { Loc.T("gui.shop.hb"), Loc.T("gui.shop.gf"), Loc.T("gui.shop.ff"), Loc.T("gui.shop.mf"), Loc.T("gui.shop.cw") };	// wie ShopChoice.Keys
			Hose = " " + Loc.T("gui.hose");
			ShowDebug = " " + Loc.T("gui.debug");
			DebugLog = " " + Loc.T("gui.debuglog");
			OwnLog = " " + Loc.T("gui.ownlog");
			TipHose = Tip("gui.hose", "tip.hose");
			TipShowDebug = Tip("gui.debug", "tip.debug");
			TipDebugLog = Tip("gui.debuglog", "tip.debuglog");
			TipOwnLog = Tip("gui.ownlog", "tip.ownlog");
			TipLocos = Tip("gui.locos", "tip.locos");
			HintNotAllowed = Loc.T("hint.notallowed");
			HintPlace = Loc.T("hint.place");
			HintNoLoco = Loc.T("hint.noloco");
			HintOccupied = Loc.T("hint.occupied");
			HintCoupled = Loc.T("hint.coupled");
			WiredLift = Loc.T("wired.lift");
			WiredRelease = Loc.T("wired.release");
			WiredNone = Loc.T("wired.none");
			priceKey = int.MinValue;
		}

		private static string Tip(string title, string text) => "<b>" + Loc.T(title) + "</b>\n" + Loc.T(text);

		public static string ForPrice(int price)
		{
			if (price != priceKey)
			{
				priceKey = price;
				priceTip = "<b>" + Price + "</b>\n" + Loc.T("tip.price", "$" + price.ToString("N0"), "$" + (price * 2).ToString("N0")) + "\n" +
					Loc.T("tip.price.input", "$" + SettingsGui.PriceMin.ToString("N0"), "$" + SettingsGui.PriceMax.ToString("N0"));
			}
			return priceTip;
		}
	}

	internal static class SettingsGui
	{
		private static GUIStyle? tipStyle;
		private static Rect areaScreen;
		private static FieldInfo? ummRect;
		private static PropertyInfo? ummInstance;
		private static bool ummSearched;

		public static void Draw(UnityModManager.ModEntry modEntry)
		{
			CaptureArea();
			var s = Main.Local;

			if (Mp.IsClient)
			{
				GUILayout.BeginVertical("box");
				GUILayout.Label(UiText.Client);
				GUILayout.Label(UiText.ClientText);
				GUILayout.EndVertical();
			}
			else
			{
				GUILayout.BeginVertical("box");
				GUILayout.Label(UiText.Item);
				int price = PriceInput(s.price, UiText.ForPrice(s.price));
				if (price != s.price)
				{
					s.price = price;
					Main.RulesChanged();
				}
				DrawShops(s);
				GUILayout.EndVertical();
				GUILayout.Space(6);

				GUILayout.BeginVertical("box");
				GUILayout.Label(UiText.Function);
				bool hose = Toggle(s.connectHose, UiText.Hose, UiText.TipHose);
				GUILayout.BeginHorizontal();
				GUILayout.Label(UiText.Clash, GUILayout.ExpandWidth(false));
				Tip(UiText.TipClash);
				GUILayout.Space(12);
				int clash = GUILayout.Toolbar(Mathf.Clamp(s.clash, 0, 2), UiText.ClashOptions, GUILayout.ExpandWidth(false));
				GUILayout.FlexibleSpace();
				GUILayout.EndHorizontal();
				if (hose != s.connectHose || clash != s.clash)
				{
					s.clash = clash;
					s.connectHose = hose;
					Main.RulesChanged();
				}
				GUILayout.EndVertical();
				GUILayout.Space(6);

				DrawLocos(s);
			}

			if (s.showDebug)
			{
				GUILayout.Space(6);
				GUILayout.BeginVertical("box");
				GUILayout.Label(UiText.Debug);
				s.debugLog = Toggle(s.debugLog, UiText.DebugLog, UiText.TipDebugLog);
				s.ownLogFile = Toggle(s.ownLogFile, UiText.OwnLog, UiText.TipOwnLog);
				GUILayout.EndVertical();
			}

			// Debug-Hauptschalter: ganz unten rechts
			GUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			s.showDebug = GUILayout.Toggle(s.showDebug, UiText.ShowDebug, GUILayout.ExpandWidth(false));
			Tip(UiText.TipShowDebug);
			GUILayout.Space(8);
			GUILayout.EndHorizontal();

			DrawTooltip();
		}

		private const int LocosPerRow = 4;

		private static void DrawShops(ShuntingCouplerSettings s)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label(UiText.Shops, GUILayout.ExpandWidth(false));
			Tip(UiText.TipShops);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			for (int i = 0; i < ShopChoice.Keys.Length; i += LocosPerRow)
			{
				GUILayout.BeginHorizontal();
				for (int k = i; k < ShopChoice.Keys.Length && k < i + LocosPerRow; k++)
				{
					string key = ShopChoice.Keys[k];
					bool on = ShopChoice.Has(s.shops, key);
					if (GUILayout.Toggle(on, UiText.ShopNames[k], GUILayout.Width(180f)) == on)
						continue;
					s.shops = Locos.With(s.shops, key, !on);
					Main.RulesChanged();
				}
				GUILayout.FlexibleSpace();
				GUILayout.EndHorizontal();
			}
		}

		private static void DrawLocos(ShuntingCouplerSettings s)
		{
			GUILayout.BeginVertical("box");
			GUILayout.BeginHorizontal();
			GUILayout.Label(UiText.Locos, GUILayout.ExpandWidth(false));
			Tip(UiText.TipLocos);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			var all = Locos.All();
			for (int i = 0; i < all.Count; i += LocosPerRow)
			{
				GUILayout.BeginHorizontal();
				for (int k = i; k < all.Count && k < i + LocosPerRow; k++)
				{
					bool on = Locos.Has(s.locos, all[k].Key);
					if (GUILayout.Toggle(on, all[k].Label, GUILayout.Width(180f)) == on)
						continue;
					s.locos = Locos.With(s.locos, all[k].Key, !on);
					Main.RulesChanged();
				}
				GUILayout.FlexibleSpace();
				GUILayout.EndHorizontal();
			}
			GUILayout.EndVertical();
		}

		// ---- Bausteine ----
		private static void Tip(string tip)
		{
			tipStyle ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.8f, 0.3f) } };
			GUILayout.Label(new GUIContent(" ?", tip), tipStyle, GUILayout.ExpandWidth(false));
		}

		private static bool Toggle(bool value, string label, string tip)
		{
			GUILayout.BeginHorizontal();
			value = GUILayout.Toggle(value, label, GUILayout.ExpandWidth(false));
			Tip(tip);
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			return value;
		}

		public const int PriceMin = 1000, PriceMax = 250000, PriceStep = 1000;
		private const string PriceField = "ShuntingCoupler.Price";
		private static string priceText = "";
		private static int priceTextFor = -1;
		private static bool priceFocused, priceEdited;

		/// <summary>Preis zum Eintippen. Gilt sofort, das Feld zeigt den gerundeten Wert nach Enter oder dem Verlassen.</summary>
		private static int PriceInput(int price, string tip)
		{
			Event e = Event.current;
			if (priceFocused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
			{
				GUIUtility.keyboardControl = 0;
				priceTextFor = -1;
				e.Use();
			}
			else if (!priceFocused && e.type == EventType.Layout && (priceEdited || priceTextFor != price))
				priceTextFor = -1;
			if (priceTextFor < 0)
			{
				priceText = price.ToString();
				priceTextFor = price;
				priceEdited = false;
			}

			GUILayout.BeginHorizontal();
			GUILayout.Label(UiText.Price, GUILayout.ExpandWidth(false));
			Tip(tip);
			GUILayout.Space(12);
			GUILayout.Label("$", GUILayout.ExpandWidth(false));
			GUI.SetNextControlName(PriceField);
			string typed = GUILayout.TextField(priceText, 7, GUILayout.Width(90f));
			if (e.type == EventType.Repaint)
				priceFocused = GUI.GetNameOfFocusedControl() == PriceField;		// erst nach dem Feld verlässlich
			GUILayout.FlexibleSpace();
			GUILayout.EndHorizontal();
			if (typed == priceText)
				return price;

			priceText = "";
			foreach (char c in typed)
				if (c >= '0' && c <= '9')
					priceText += c;
			priceEdited = true;
			if (!int.TryParse(priceText, out int value) || value < PriceMin)
				return price;			// noch nicht fertig getippt
			value = Mathf.Clamp(Mathf.RoundToInt(value / (float)PriceStep) * PriceStep, PriceMin, PriceMax);
			priceTextFor = value;
			return value;
		}

		// ---- Tooltip (gezeichnet vom TooltipOverlay, nie in Draw) ----
		private static void CaptureArea()
		{
			Rect r = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true));
			if (Event.current.type != EventType.Repaint)
				return;
			Vector2 tl = GUIUtility.GUIToScreenPoint(new Vector2(r.x, r.y));
			areaScreen = new Rect(tl.x, tl.y, r.width, 0f);
		}

		private static Rect UmmWindow()
		{
			try
			{
				if (!ummSearched)
				{
					ummSearched = true;
					const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
					ummRect = typeof(UnityModManager.UI).GetField("mWindowRect", all);
					ummInstance = typeof(UnityModManager.UI).GetProperty("Instance", all);
				}
				object? ui = ummInstance?.GetValue(null);
				if (ummRect != null && ui != null && ummRect.GetValue(ui) is Rect w && w.width > 10f && w.height > 10f)
					return w;
			}
			catch { }
			float sy = Mathf.Abs(GUI.matrix.m11) > 0.0001f ? GUI.matrix.m11 : 1f;
			float sx = Mathf.Abs(GUI.matrix.m00) > 0.0001f ? GUI.matrix.m00 : 1f;
			return new Rect(0f, 0f, Screen.width / sx, Screen.height / sy);
		}

		private static void DrawTooltip()
		{
			if (Event.current.type != EventType.Repaint)
				return;
			string tip = GUI.tooltip;
			GUI.tooltip = string.Empty;
			if (string.IsNullOrEmpty(tip))
				return;

			Vector2 mouse = GUIUtility.GUIToScreenPoint(Event.current.mousePosition);
			Rect win = UmmWindow();
			float xMin = Mathf.Max(areaScreen.xMin, win.xMin), xMax = Mathf.Min(areaScreen.xMax, win.xMax);
			if (areaScreen.width <= 10f || xMax - xMin < 200f) { xMin = win.xMin; xMax = win.xMax; }
			TooltipOverlay.Show(tip, mouse, new Rect(xMin, win.yMin, xMax - xMin, win.height), GUI.matrix, GUI.skin);
		}
	}
}