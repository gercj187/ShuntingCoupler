using MPAPI;
using MPAPI.Interfaces;
using MPAPI.Types;

namespace ShuntingCoupler.Multiplayer
{
	/// <summary>Nur Senden/Empfangen. Die Logik liegt in ShuntingCoupler.dll (Mp, CouplerUnit).</summary>
	public sealed class Bridge : IMpBridge
	{
		private bool hooked;

		public void Init(string modId)
		{
			if (hooked || !MultiplayerAPI.IsMultiplayerLoaded)
				return;
			hooked = true;
			MultiplayerAPI.Instance.SetModCompatibility(modId, MultiplayerCompatibility.All);
			MultiplayerAPI.ServerStarted += OnServer;
			MultiplayerAPI.ClientStarted += OnClient;
			MultiplayerAPI.ServerStopped += Mp.OnSessionEnded;
			MultiplayerAPI.ClientStopped += Mp.OnSessionEnded;
			if (MultiplayerAPI.Server != null)
				OnServer(MultiplayerAPI.Server);
			if (MultiplayerAPI.Client != null)
				OnClient(MultiplayerAPI.Client);
		}

		public bool IsConnected() => MultiplayerAPI.IsMultiplayerLoaded && MultiplayerAPI.Instance.IsConnected;
		public bool IsHost() => MultiplayerAPI.Instance.IsHost;

		public bool TryGetNetId(TrainCar car, out ushort netId) => MultiplayerAPI.Instance.TryGetNetId(car, out netId);
		public TrainCar? GetCar(ushort netId) => MultiplayerAPI.Instance.TryGetObjectFromNetId(netId, out TrainCar car) ? car : null;

		// ---- Host ----
		private static void OnServer(IServer server)
		{
			server.RegisterPacket<CouplerUnitPacket>((p, sender) =>
			{
				if (!sender.IsHost)
					Mp.OnUnitFromClient(FromPacket(p), sender.PlayerId);
			});
			server.OnPlayerReady += p =>
			{
				if (!p.IsHost)
					Mp.OnPlayerReady(p.PlayerId);
			};
			server.OnPlayerDisconnected += p => Mp.OnPlayerLeft(p.PlayerId);
		}

		public void SendUnitToClients(UnitWire w, int exceptPlayer, int onlyPlayer)
		{
			var server = MultiplayerAPI.Server;
			if (server == null)
				return;
			if (onlyPlayer >= 0)
			{
				var one = server.GetPlayer((byte)onlyPlayer);
				if (one != null)
					server.SendPacketToPlayer(ToPacket(w), one);
				return;
			}
			server.SendPacketToAll(ToPacket(w), true, true, exceptPlayer >= 0 ? server.GetPlayer((byte)exceptPlayer) : null);
		}

		public void SendCouple(CoupleWire w)
		{
			MultiplayerAPI.Server?.SendPacketToAll(new CouplerCouplePacket
			{
				Car = w.Car, Front = w.Front, OtherCar = w.OtherCar, OtherFront = w.OtherFront, Couple = w.Couple, Hose = w.Hose,
			}, true, true);
		}

		public void SendRules(int price, bool connectHose, string locos, string shops, int clash, int onlyPlayer)
		{
			var server = MultiplayerAPI.Server;
			if (server == null)
				return;
			var p = new CouplerRulesPacket { Price = price, ConnectHose = connectHose, Locos = locos, Shops = shops, Clash = clash };
			if (onlyPlayer < 0)
			{
				server.SendPacketToAll(p, true, true);
				return;
			}
			var one = server.GetPlayer((byte)onlyPlayer);
			if (one != null)
				server.SendPacketToPlayer(p, one);
		}

		// ---- Client ----
		private static void OnClient(IClient client)
		{
			client.RegisterPacket<CouplerUnitPacket>(p => { if (!MultiplayerAPI.Instance.IsHost) Mp.OnUnitFromHost(FromPacket(p)); });
			client.RegisterPacket<CouplerRulesPacket>(p => { if (!MultiplayerAPI.Instance.IsHost) Mp.OnRulesFromHost(p.Price, p.ConnectHose, p.Locos, p.Shops, p.Clash); });
			client.RegisterPacket<CouplerCouplePacket>(p =>
			{
				if (!MultiplayerAPI.Instance.IsHost)
					Mp.OnCoupleFromHost(new CoupleWire { Car = p.Car, Front = p.Front, OtherCar = p.OtherCar, OtherFront = p.OtherFront, Couple = p.Couple, Hose = p.Hose });
			});
		}

		public void SendUnitToServer(UnitWire w) => MultiplayerAPI.Client?.SendPacketToServer(ToPacket(w));

		private static CouplerUnitPacket ToPacket(UnitWire w) =>
			new() { Car = w.Car, Front = w.Front, Mounted = w.Mounted, Lowered = w.Lowered, Open = w.Open, Edge = w.Edge, Break = w.Break };

		private static UnitWire FromPacket(CouplerUnitPacket p) =>
			new() { Car = p.Car, Front = p.Front, Mounted = p.Mounted, Lowered = p.Lowered, Open = p.Open, Edge = p.Edge, Break = p.Break };
	}
}
