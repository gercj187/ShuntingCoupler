//FILE:		Loc.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using I2.Loc;
using Newtonsoft.Json.Linq;

namespace ShuntingCoupler
{
	/// <summary>Immer die Spielsprache. Texte aus lang\*.json, Wechsel nur über das I2-Event.</summary>
	public static class Loc
	{
		private static readonly Dictionary<string, Dictionary<string, string>> langs = new();
		private static Dictionary<string, string> english = new();
		private static Dictionary<string, string> current = new();
		private static bool subscribed;

		public static string Code { get; private set; } = "";

		public static event Action? LanguageChanged;

		public static void Init(string modPath)
		{
			LoadFiles(modPath);
			english = langs.TryGetValue("en", out var en) ? en : new Dictionary<string, string>();
			Refresh();

			if (!subscribed)
			{
				LocalizationManager.OnLocalizeEvent += Refresh;
				subscribed = true;
			}
		}

		public static void Shutdown()
		{
			if (subscribed)
			{
				LocalizationManager.OnLocalizeEvent -= Refresh;
				subscribed = false;
			}
		}

		/// <summary>Nur aus dem I2-Event (und einmal in Init) aufrufen – nie aus Update/OnGUI.</summary>
		public static void Refresh()
		{
			string code = ResolveCode();
			if (code == Code)
				return;

			Code = code;
			current = langs.TryGetValue(code, out var dict) ? dict : english;
			ModLog.Info("Sprache: " + code);
			LanguageChanged?.Invoke();
		}

		public static string T(string key)
		{
			if (current.TryGetValue(key, out var text))
				return text;
			if (english.TryGetValue(key, out var en))
				return en;
			return key;
		}

		public static string T(string key, params object[] args)
		{
			try { return string.Format(T(key), args); }
			catch (FormatException) { return T(key); }
		}

		private static string ResolveCode()
		{
			string game = "";
			try { game = LocalizationManager.CurrentLanguageCode ?? ""; }
			catch { /* I2 noch nicht bereit */ }
			return Map(game);
		}

		private static string Map(string game)
		{
			if (string.IsNullOrEmpty(game))
				return "en";
			string g = game.ToLowerInvariant();
			if (g.StartsWith("zh"))
				return g.Contains("tw") || g.Contains("hant") ? "zh-TW" : "zh-CN";
			if (g.StartsWith("pt"))
				return g.Contains("br") ? "pt-BR" : "pt-PT";
			if (g.StartsWith("nb") || g.StartsWith("nn"))
				return "no";
			string two = g.Length >= 2 ? g.Substring(0, 2) : g;
			return langs.ContainsKey(two) ? two : "en";
		}

		private static void LoadFiles(string modPath)
		{
			string dir = Path.Combine(modPath, "lang");
			if (!Directory.Exists(dir))
				return;

			foreach (string file in Directory.GetFiles(dir, "*.json"))
			{
				try
				{
					string code = Path.GetFileNameWithoutExtension(file);
					string json = File.ReadAllText(file, new UTF8Encoding(false)).TrimStart('\uFEFF');
					var dict = new Dictionary<string, string>();
					foreach (var p in JObject.Parse(json).Properties())
						dict[p.Name] = p.Value.ToString();
					langs[code] = dict;
				}
				catch (Exception e)
				{
					ModLog.Warning("Sprachdatei fehlerhaft: " + Path.GetFileName(file) + " – " + e.Message);
				}
			}
		}
	}
}
