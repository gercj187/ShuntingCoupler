//FILE:		Settings.cs

using UnityModManagerNet;

namespace ShuntingCoupler
{
	/// <summary>Lokale Einstellungen. Werte vom Host landen NIE hier, sondern nur in Main.HostRules (Speicher).</summary>
	public class ShuntingCouplerSettings : UnityModManager.ModSettings
	{
		public const int DefaultPrice = 25000;
		public int price = DefaultPrice;	// Ladenpreis
		public int version = 0;				// Stand der gespeicherten Datei, siehe Upgrade
		public string shops = ShopChoice.Default;	// Läden, in denen es sie gibt, siehe ShopChoice
		public bool connectHose = true;		// Bremsschlauch beim Kuppeln mit verbinden

		public int clash = 0;				// Rangierkupplung gegen Rangierkupplung: 0 = nichts, 1 = fallen ab, 2 = zerstört
		public string locos = Locos.Default;	// erlaubte Loktypen, siehe Locos

		// Debug
		public bool showDebug = false;		// Hauptschalter: blendet nur den Debug-Bereich ein
		public bool debugLog = true;
		public bool ownLogFile = true;

		/// <summary>Gespeicherte alte Standardwerte auf die neuen heben, selbst gewählte Werte bleiben.</summary>
		public void Upgrade()
		{
			if (version < 1 && price == 15000)
				price = DefaultPrice;
			version = 1;
		}

		public override void Save(UnityModManager.ModEntry modEntry) => Save(this, modEntry);
	}

	/// <summary>Regeln, die im Multiplayer der Host vorgibt.</summary>
	public sealed class Rules
	{
		public int Price;
		public bool ConnectHose;
		public string Locos = "";
		public string Shops = "";
		public int Clash;
	}
}
