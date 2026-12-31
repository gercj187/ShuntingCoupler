using MPAPI.Interfaces.Packets;

namespace ShuntingCoupler.Multiplayer
{
	/// <summary>Beide Richtungen: Zustand einer Kupplung.</summary>
	public class CouplerUnitPacket : IPacket
	{
		public ushort Car { get; set; }
		public bool Front { get; set; }
		public bool Mounted { get; set; }
		public bool Lowered { get; set; }
		public bool Open { get; set; }
		public bool Edge { get; set; }
		public byte Break { get; set; }
	}

	/// <summary>Host → Clients: Fahrzeuge kuppeln/entkuppeln.</summary>
	public class CouplerCouplePacket : IPacket
	{
		public ushort Car { get; set; }
		public bool Front { get; set; }
		public ushort OtherCar { get; set; }
		public bool OtherFront { get; set; }
		public bool Couple { get; set; }
		public bool Hose { get; set; }
	}

	/// <summary>Host → Clients: Einstellungen (nur für die Runde, nie gespeichert).</summary>
	public class CouplerRulesPacket : IPacket
	{
		public int Price { get; set; }
		public bool ConnectHose { get; set; }
		public string Locos { get; set; } = "";
		public string Shops { get; set; } = "";
		public int Clash { get; set; }
	}
}
