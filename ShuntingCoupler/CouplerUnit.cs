//FILE:		CouplerUnit.cs

using System.Collections.Generic;
using DV.CabControls;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// Logik einer montierten Rangierkupplung an einem Fahrzeugende.
	/// Sitzt am Gadget selbst oder (Multiplayer) an einer reinen Anzeige-Kopie, wenn das Gadget einem anderen Spieler gehört.
	/// Kuppeln und Entkuppeln entscheidet nur der Host bzw. der Einzelspieler.
	/// </summary>
	public sealed class CouplerUnit : MonoBehaviour
	{
		private const float MoveSeconds = 5f;			// Heben bzw. Senken
		private const float CatchSideways = 0.35f;
		private const float RearmDistance = 0.35f;		// nach dem Öffnen: ab hier zählt die nächste Berührung
		private const float CheckInterval = 0.05f, JointInterval = 0.25f;

		// Darstellung
		private const float JawDistance = 0.855f;		// Hauptbolzen → Klauen
		private const float SpringIn = -0.075f, SpringOut = 0.07f;
		private const float SpringRest = -0.0025f;		// Ruhelage des Kopfs: 50 % des Wegs, federt von dort auf Zug und Druck
		private const float MaxYaw = 25f, MaxPitch = 12f, MaxHookMove = 0.3f;
		private const float PushForce = 20000f;			// N, drückt den Wagen langsam bis zum Anschlag weg
		private const float PushDamping = 300000f;		// N je m/s → höchstens gut 6 cm/s
		private const float DriveSpring = 500000f;		// N/m gekuppelt (Werte im Spiel vom Nutzer ermittelt)
		private const float DriveDamping = 150000f;	// N je m/s
		private const float DriveForce = 80000f;
		private const float PushTime = 30f;				// s nach dem Lösen, danach dürfen die Wagen wieder ruhen
		private const float HeadFront = 0.945f;			// Hauptbolzen → Vorderkante des Kopfs
		private const float FrameFront = 0.172f;		// Hauptbolzen → Vorderkante des Rahmens (hochgeklappte Kupplung)
		private const float ClashSpeed = 0.1f;			// m/s, ab diesem Tempo gehen zwei Rangierkupplungen kaputt
		private const float JointAnchorGap = 0.2f;		// Joint-Anker sitzen je 0,1 m hinter den Kupplungspunkten
		private const float DetailDistanceSqr = 60f * 60f;

		public static readonly List<CouplerUnit> All = new();

		public TrainCar? Car { get; private set; }
		public Coupler? Coupler { get; private set; }
		public bool Front { get; private set; }
		public bool IsReplica { get; private set; }
		public byte Owner { get; set; }
		public bool Lowered { get; private set; }		// gewünschte Stellung
		/// <summary>Klauen offen, Lösehebel oben. Schließt bei der nächsten Berührung von selbst.</summary>
		public bool IsOpen { get; private set; }

		/// <summary>Kupplung geht kaputt: 1 = fällt ab, 2 = zerstört. Abbauen übernimmt das Gadget.</summary>
		public event System.Action<int>? Broken;
		private bool breaking;

		/// <summary>Stellung geändert (Schalter, Fernsteuerung oder anderer Spieler).</summary>
		public event System.Action? Moved;

		private CouplerVisual? visual;
		private ControlImplBase? leverControl;
		private float lift = 1f;						// 0 = unten, 1 = oben
		private float jaw;
		private bool latched;							// Wagen steht nach dem Öffnen noch an
		private float nextCheck, nextJoint;
		private float looseLimit;						// Joint-Länge, einmal je Ankuppeln berechnet (0 = offen)
		private Coupler? nearby;						// ungekuppeltes Fahrzeug direkt vor der Kupplung
		private ChainCouplerInteraction? chain;
		private int chainRefresh;
		private bool hookBlocked;
		private float pushUntil;
		private bool sendPending;
		private float nextSend;

		private float yaw, pitch;
		private float spring, springSpeed;
		private Vector3 hookPos;						// Haken der Lok relativ zu diesem Objekt
		private Vector3 lastVelocity, accel;
		private float along;							// Beschleunigung längs der Kupplung

		public bool FullyLowered => lift <= 0.001f;

		/// <summary>Diese Kupplung hält gerade ein Fahrzeug.</summary>
		public bool Holding => Coupler != null && FullyLowered && Coupler.IsCoupled();

		public static CouplerUnit? Find(TrainCar car, bool front, bool replicaOnly = false)
		{
			foreach (var u in All)
				if (u.Car == car && u.Front == front && (!replicaOnly || u.IsReplica))
					return u;
			return null;
		}

		// ---- Anbau ----
		public void Attach(TrainCar car, Coupler coupler, CouplerVisual vis, bool replica)
		{
			if (!replica)
			{
				var old = Find(car, coupler == car.frontCoupler, true);
				if (old != null)
					old.DestroyReplica();
			}
			Car = car;
			Coupler = coupler;
			Front = coupler == car.frontCoupler;
			IsReplica = replica;
			visual = vis;
			nearby = null;
			All.Add(this);
			coupler.Coupled += OnCoupled;
			coupler.Uncoupled += OnUncoupled;
			lift = Lowered ? 0f : 1f;
			lastVelocity = car.rb != null ? car.rb.velocity : Vector3.zero;
			chainRefresh = 1;
			ResetPose();
			ModLog.Info("Montiert: " + Describe() + (replica ? " (Anzeige-Kopie)" : ""));
			if (!replica)
				Announce();
		}

		public void Detach()
		{
			if (Car == null)
				return;
			ModLog.Info("Abgebaut: " + Describe());
			if (Coupler != null)
			{
				Coupler.Coupled -= OnCoupled;
				Coupler.Uncoupled -= OnUncoupled;
			}
			if (leverControl != null)
				leverControl.Used -= OnLever;
			leverControl = null;
			HideOwnChain(false);
			if (chain != null)
			{
				chain.StateChanged -= OnChainState;
				OwnChain.BlockHook(chain, false);
			}
			hookBlocked = false;
			chain = null;
			All.Remove(this);
			if (!IsReplica)
				Mp.SendUnit(this, false, false);
			Car = null;
			Coupler = null;
			Lowered = IsOpen = latched = sendPending = breaking = false;
			lift = 1f;
			jaw = 0f;
		}

		public void DestroyReplica()
		{
			if (!IsReplica)
				return;
			Detach();
			Destroy(gameObject);
		}

		private void OnDestroy()
		{
			if (Car != null && !UnloadWatcher.isUnloading)
				Detach();
			All.Remove(this);
		}

		/// <summary>Anzeige-Kopie für das Gadget eines anderen Spielers.</summary>
		public static CouplerUnit? CreateReplica(TrainCar car, bool front)
		{
			Coupler c = front ? car.frontCoupler : car.rearCoupler;
			if (c == null || car.interior == null || !CouplerModel.Load(Main.Mod.Path))
				return null;
			Mount.GetPose(car, c, out Vector3 pos, out Quaternion rot);
			var root = new GameObject("ShuntingCoupler_Replica");
			root.SetActive(false);				// Steuerelement erst nach dem Aufbau starten
			root.transform.SetParent(car.interior, false);
			root.transform.localPosition = pos;
			root.transform.localRotation = rot;
			var vis = CouplerModel.Create(root.transform, true).AddComponent<CouplerVisual>();
			LeverButton.Add(vis);
			var unit = root.AddComponent<CouplerUnit>();
			root.SetActive(true);
			unit.Attach(car, c, vis, true);
			return unit;
		}

		/// <summary>Lage des Modells: hängt mit dem Maul am Zughaken der Lok und macht dessen Bewegung in Kurven mit.</summary>
		private void PlaceAtHook()
		{
			Vector3 throat = Quaternion.Euler(0f, yaw, 0f) * Mount.Throat;
			visual!.transform.localPosition = hookPos - throat + Mount.Offset;
		}

		private Vector3 HookTarget()
		{
			if (!Mount.GetHook(Car!, Coupler!, out Vector3 hook))
				return Mount.Throat;
			Vector3 p = Quaternion.Inverse(transform.localRotation) * (hook - transform.localPosition);
			return Mount.Throat + Vector3.ClampMagnitude(p - Mount.Throat, MaxHookMove);
		}

		private string Describe() => (Car != null ? Car.ID : "?") + (Front ? " vorn" : " hinten");

		// ---- Befehle ----
		/// <summary>Stellung beim Laden setzen, ohne Bewegung.</summary>
		public void Restore(bool lowered, bool open)
		{
			Lowered = lowered;
			IsOpen = open;
			lift = lowered ? 0f : 1f;
			jaw = open ? 1f : 0f;
			latched = lowered;		// nach dem Laden nicht von selbst an daneben stehende Wagen kuppeln
			ResetPose();
			Announce();
		}

		public void SetLowered(bool lowered, bool announce)
		{
			if (Lowered == lowered)
				return;
			Lowered = lowered;
			if (!lowered)
				latched = false;
			ModLog.Info(Describe() + (lowered ? ": senken" : ": heben") + (Coupler != null && Coupler.IsCoupled() ? " (wartet, noch gekuppelt)" : ""));
			if (announce)
				Mp.SendUnit(this, true, false);
			Moved?.Invoke();
		}

		/// <summary>Öffnen (Schalter oder Lösehebel): entkuppelt und bleibt offen bis zur nächsten Berührung.</summary>
		public void Open(bool announce)
		{
			IsOpen = true;
			latched = true;
			ModLog.Info(Describe() + ": geöffnet");
			if (Mp.IsAuthority)
				TryUncouple();
			if (announce)
				Mp.SendUnit(this, true, true);
		}

		public void SetOpen(bool open)
		{
			if (IsOpen == open)
				return;
			IsOpen = open;
			latched = open;
		}

		/// <summary>Roter Hebel angeklickt: nur lösen. Schließen passiert allein durch die nächste Berührung.</summary>
		private void OnLever()
		{
			if (Coupler != null && (!IsOpen || Coupler.IsCoupled()))
				Open(true);
		}

		private void Announce()
		{
			sendPending = Mp.Active;
			nextSend = 0f;
		}

		private void TryUncouple()
		{
			if (!Holding || Car == null || Coupler == null)
				return;
			ModLog.Info(Describe() + ": entkuppeln von " + Coupler.coupledTo.train.ID);
			Coupler.Uncouple(true);
			Mp.SendUncouple(Car, Front);
		}

		private void OnCoupled(object sender, CoupleEventArgs e)
		{
			IsOpen = false;			// Klauen schnappen zu
			latched = false;
			nearby = null;
			nextJoint = looseLimit = 0f;
			chainRefresh = 2;
		}

		private void OnUncoupled(object sender, UncoupleEventArgs e)
		{
			latched = true;
			looseLimit = 0f;
			pushUntil = Time.time + PushTime;
			nearby = e.otherCoupler;		// Feder bleibt gestaucht, solange der Wagen noch anliegt
			chainRefresh = 2;
		}

		// ---- Ablauf ----
		private void Update()
		{
			if (Car == null || Coupler == null)
				return;

			// Hebt und senkt nur, solange nichts gekuppelt ist
			float dt = Time.deltaTime;
			bool coupled = Coupler.IsCoupled();
			float goal = Lowered ? 0f : 1f;
			if (lift != goal && !coupled)
				lift = Mathf.MoveTowards(lift, goal, dt / MoveSeconds);
			if (lift > 0.5f)
				latched = false;		// hochgeklappt berührt sie nichts; nach dem Senken darf sie sofort greifen
			jaw = Mathf.MoveTowards(jaw, IsOpen && !coupled ? 1f : 0f, dt * (IsOpen ? 5f : 12f));

			if (leverControl == null && visual != null && visual.Lever.TryGetComponent(out leverControl))
				leverControl!.Used += OnLever;		// das Spiel legt den Knopf erst beim Start des Modells an
			if (chain == null)
				FindChain();
			if (chainRefresh > 0 && --chainRefresh == 0)
				HideOwnChain(true);
			if (chain != null && hookBlocked != Lowered)
			{
				hookBlocked = Lowered;		// unten: keine Kuppelkette eines Wagens an diesen Haken
				OwnChain.BlockHook(chain, Lowered);
			}

			if (sendPending && Time.unscaledTime >= nextSend)
			{
				nextSend = Time.unscaledTime + 0.5f;
				sendPending = !Mp.SendUnit(this, true, false);
			}

			if (coupled)
			{
				if (FullyLowered && Time.time >= nextJoint)
				{
					nextJoint = Time.time + JointInterval;
					KeepLoose();
				}
			}
			else if (!FullyLowered)
				nearby = null;
			else if (Time.time >= nextCheck)
			{
				nextCheck = Time.time + CheckInterval;
				nearby = Coupler.GetFirstCouplerInRange(1.6f);
				if (Lowered && Mp.IsAuthority)
					CheckCouple(nearby);
			}
		}

		// ---- Kupplung wie "lose eingehängt", aber so lang wie die ganz ausgezogene Rangierkupplung ----
		/// <summary>Größter Abstand der Kupplungspunkte, bei dem der Wagenhaken noch im Kopf sitzt.</summary>
		private static float Reach(Coupler own, Coupler other, float headTravel) =>
			JawDistance + headTravel - Mount.ThroatForward + Mount.Offset.z - HookDepth(own) - HookDepth(other);

		/// <summary>Wie weit der Hakenpunkt hinter dem Kupplungspunkt liegt.</summary>
		private static float HookDepth(Coupler c)
		{
			Mount.GetHook(c.train, c, out Vector3 hook);
			Transform car = c.train.transform;
			Vector3 back = car.InverseTransformPoint(c.transform.position) - hook;
			return Mathf.Clamp(Vector3.Dot(back, car.InverseTransformDirection(c.transform.forward)), 0.25f, 0.5f);
		}

		private void KeepLoose()
		{
			Coupler own = Coupler!;
			if (own.coupledTo == null)
				return;
			Coupler other = own.coupledTo;
			Coupler main = own.rigidCJ != null ? own : other;
			var joint = main.rigidCJ;
			if (joint == null || joint.zMotion == ConfigurableJointMotion.Locked)
				return;			// z. B. feste Verbindung Lok–Tender

			if (own.IsTightened() || other.IsTightened())
			{
				Coupler holder = own.IsTightened() ? own : other;
				var keep = main.state;
				main.SetChainTight(false);
				main.state = keep;
				holder.state = ChainCouplerInteraction.State.Attached_Loose;
			}
			else if (main.IsJointAdaptationActive)
				return;

			if (looseLimit <= 0f)
			{
				looseLimit = Mathf.Clamp(Reach(own, other, SpringOut) + JointAnchorGap, 0.25f, 0.5f);
				ModLog.Info(Describe() + ": lose gekuppelt, Joint-Länge " + looseLimit.ToString("0.00") + " m");
			}
			if (Mathf.Abs(joint.linearLimit.limit - looseLimit) > 0.002f)
				main.StartJointAdaptation(looseLimit);

			// Feder hält den Kopf in der Ruhelage: zieht zusammen, wenn er weiter draußen ist, und drückt, wenn er gestaucht ist
			if (Mp.IsAuthority && joint.zDrive.maximumForce != DriveForce)
			{
				joint.targetPosition = (main.isFrontCoupler ? Vector3.forward : Vector3.back) * (looseLimit - (SpringOut - SpringRest));
				joint.zDrive = new JointDrive { positionSpring = DriveSpring, positionDamper = DriveDamping, maximumForce = DriveForce };
			}
		}

		private void CheckCouple(Coupler? other)
		{
			if (Coupler == null || Car == null || Car.derailed)
				return;
			if (other == null)
			{
				latched = false;
				return;
			}
			Vector3 rel = other.transform.position - Coupler.transform.position;
			float ahead = Vector3.Dot(rel, Coupler.transform.forward);
			var opposite = Find(other.train, other == other.train.frontCoupler);
			if (opposite != null)
			{
				// Rangierkupplung kuppelt nie mit Rangierkupplung
				CheckClash(opposite, ahead, rel);
				return;
			}
			if (latched)
			{
				if (ahead > RearmDistance)
					latched = false;
				return;
			}
			if (ahead > Mathf.Clamp(Reach(Coupler, other, SpringRest + 0.01f), 0.03f, 0.15f) || Mathf.Abs(Vector3.Dot(rel, Coupler.transform.right)) > CatchSideways)
				return;
			if (other.train.derailed || Car.preventCouple)
				return;

			bool hose = Main.Rules.ConnectHose;
			ModLog.Info(Describe() + ": kuppelt an " + other.train.ID + " (Abstand " + ahead.ToString("0.00") + " m, Schlauch " + (hose ? "ja" : "nein") + (IsOpen ? ", war offen" : "") + ")");
			DoCouple(Coupler, other, hose);
			if (Coupler.IsCoupled())
				Mp.SendCouple(Car, Front, other.train, other == other.train.frontCoupler, hose);
		}

		/// <summary>Der gesenkte Kopf stößt gegen den Kopf der anderen Rangierkupplung oder, ist die hochgeklappt, gegen ihren Rahmen.</summary>
		private void CheckClash(CouplerUnit opposite, float ahead, Vector3 rel)
		{
			int mode = Main.Rules.Clash;
			if (mode == 0 || breaking || opposite.breaking || opposite.Coupler == null || opposite.Car == null)
				return;
			float touch = HeadFront + (opposite.FullyLowered ? HeadFront : FrameFront) + 2f * (Mount.Offset.z - Mount.ThroatForward) - HookDepth(Coupler!) - HookDepth(opposite.Coupler);
			if (ahead > touch || Mathf.Abs(Vector3.Dot(rel, Coupler!.transform.right)) > CatchSideways)
				return;
			if (Vector3.Dot(Car!.rb.velocity - opposite.Car.rb.velocity, Coupler.transform.forward) < ClashSpeed)
				return;
			ModLog.Info(Describe() + " gegen " + opposite.Describe() + ": Rangierkupplungen kollidieren, " + (mode == 1 ? "fallen ab" : "werden zerstört"));
			opposite.Break(mode);
			Break(mode);
		}

		public void Break(int mode)
		{
			if (breaking)
				return;
			breaking = true;
			if (IsReplica)
				Mp.SendBreak(this, mode);
			else
				Broken?.Invoke(mode);
		}

		public static void DoCouple(Coupler own, Coupler other, bool hose)
		{
			if (own.IsCoupled() || other.IsCoupled())
				return;
			AirCocks.CouplingWithoutHose = !hose;		// dann bleiben Schlauch und Hähne beider Seiten unberührt
			try { own.CoupleTo(other, true, false); }
			finally { AirCocks.CouplingWithoutHose = false; }
			if (own.IsCoupled())
				Find(own.train, own.isFrontCoupler)?.KeepLoose();
		}

		// ---- Darstellung: Haken folgen, Kopf federn, Schlauch schwingen ----
		private void FixedUpdate()
		{
			if (Car == null || Car.rb == null || Coupler == null)
				return;
			Vector3 v = Car.rb.velocity;
			Vector3 a = Vector3.ClampMagnitude((v - lastVelocity) / Time.fixedDeltaTime, 25f);
			lastVelocity = v;
			accel = Vector3.Lerp(accel, a, 0.35f);
			along = Vector3.Dot(accel, Coupler.transform.forward);
			if (Time.time < pushUntil && nearby != null && FullyLowered && Mp.IsAuthority && !Coupler.IsCoupled())
				PushAway(nearby);
		}

		/// <summary>Nach dem Lösen: gestauchte Feder schiebt den Wagen weg, bis sie entspannt ist.</summary>
		private void PushAway(Coupler other)
		{
			Rigidbody own = Car!.rb, rb = other.train.rb;
			if (rb == null || own.isKinematic || rb.isKinematic || Car.derailed || other.train.derailed)
				return;
			Vector3 dir = Coupler!.transform.forward;
			if (Vector3.Dot(other.transform.position - Coupler.transform.position, dir) >= Reach(Coupler, other, SpringRest))
				return;
			float force = Mathf.Clamp(PushForce - PushDamping * Vector3.Dot(rb.velocity - own.velocity, dir), 0f, PushForce);
			Car.ForceOptimizationState(false);
			other.train.ForceOptimizationState(false);
			rb.AddForce(dir * force);
			own.AddForce(dir * -force);
		}

		private void LateUpdate()
		{
			if (Car == null || Coupler == null || visual == null)
				return;
			float dt = Mathf.Min(Time.deltaTime, 0.05f);
			if (dt <= 0f)
				return;

			var cam = PlayerManager.ActiveCamera;
			bool near = cam != null && (cam.transform.position - transform.position).sqrMagnitude < DetailDistanceSqr;
			float angle = 90f * Mathf.SmoothStep(0f, 1f, lift);

			float yawGoal = 0f, pitchGoal = 0f, springGoal = 0f;
			bool holding = Holding;
			float room = SpringOut;		// so weit kann der Kopf heraus, bis er am Wagenhaken anliegt
			if (holding && near)
				AimAtHook(Coupler.coupledTo, out yawGoal, out pitchGoal, out springGoal);
			else if (near && FullyLowered && nearby != null)
			{
				AimAtHook(nearby, out float y, out float p, out float s);
				if (s < SpringRest + 0.02f)
				{
					// Wagen liegt an, auch nach dem Lösen: Feder bleibt gestaucht, bis er wegrollt
					yawGoal = y;
					pitchGoal = p;
					room = s;
				}
			}
			else
				springGoal = SpringRest - 0.012f * Mathf.Sin(angle * Mathf.Deg2Rad);		// hochgeklappt drückt das Gewicht des Kopfs

			float follow = 1f - Mathf.Exp(-14f * dt);
			yaw = Mathf.Lerp(yaw, yawGoal, follow);
			pitch = Mathf.Lerp(pitch, pitchGoal, follow);

			// Feder-Masse-Dämpfer, gekuppelt straffer
			float w = holding ? 26f : 14f, damp = holding ? 0.55f : 0.16f;
			float push = holding ? 0f : -along * 1.3f * Mathf.Cos(angle * Mathf.Deg2Rad);
			for (int i = 0; i < 2; i++)
			{
				float h = dt * 0.5f;
				springSpeed += (w * w * (springGoal - spring) - 2f * damp * w * springSpeed + push) * h;
				spring += springSpeed * h;
				if (spring < SpringIn || spring > SpringOut)
				{
					spring = Mathf.Clamp(spring, SpringIn, SpringOut);
					springSpeed *= -0.2f;
				}
			}
			if (spring > room)
			{
				spring = room;
				springSpeed = Mathf.Min(springSpeed, 0f);
			}

			hookPos = Vector3.Lerp(hookPos, near ? HookTarget() : Mount.Throat, follow);
			PlaceAtHook();

			visual.SetPose(angle + pitch, jaw, yaw, spring);
			if (near)
				visual.UpdateHose(dt, accel);
		}

		/// <summary>
		/// Richtung und Abstand zum Haken des anderen Fahrzeugs. Gerechnet über die Fahrzeuge selbst,
		/// nicht über deren Innenräume: die hängen je nach Reihenfolge ein Bild hinterher.
		/// </summary>
		private void AimAtHook(Coupler other, out float yawGoal, out float pitchGoal, out float springGoal)
		{
			Mount.GetHook(other.train, other, out Vector3 hook);
			Vector3 inCar = Car!.transform.InverseTransformPoint(other.train.transform.TransformPoint(hook));
			Vector3 p = Quaternion.Inverse(transform.localRotation) * (inCar - transform.localPosition) - visual!.transform.localPosition;
			float flat = Mathf.Sqrt(p.x * p.x + p.z * p.z);
			yawGoal = Mathf.Clamp(Mathf.Atan2(p.x, Mathf.Max(0.05f, p.z)) * Mathf.Rad2Deg, -MaxYaw, MaxYaw);
			pitchGoal = Mathf.Clamp(Mathf.Atan2(p.y, Mathf.Max(0.05f, flat)) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
			springGoal = Mathf.Clamp(p.magnitude - JawDistance, SpringIn, SpringOut);
		}

		private void ResetPose()
		{
			yaw = pitch = springSpeed = 0f;
			spring = SpringRest;
			hookPos = Mount.Throat;
			if (visual == null)
				return;
			PlaceAtHook();
			visual.SetPose(90f * lift, jaw, 0f, SpringRest);
			visual.SettleHose(Vector3.down * 9.81f);
		}

		// ---- Kette der Lok ausblenden, Haken bleibt ----
		private void FindChain()
		{
			var c = Coupler != null ? Coupler.ChainScript : null;
			if (c == null)
				return;
			chain = c;
			hookBlocked = false;
			c.StateChanged += OnChainState;
			chainRefresh = 2;
		}

		private void OnChainState(ChainCouplerInteraction.State _) => chainRefresh = 2;

		private void HideOwnChain(bool hide)
		{
			if (chain != null)
				OwnChain.Hide(chain, hide, Describe());
		}
	}
}
