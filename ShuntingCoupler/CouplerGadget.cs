//FILE:		CouplerGadget.cs

using DV.Customization;
using DV.Customization.Gadgets;
using DV.Customization.Gadgets.Implementations;
using DV.InventorySystem;
using DV.JObjectExtstensions;
using DV.Utils;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// Montierte Rangierkupplung. Bedient wird sie mit zwei normalen Schaltern aus dem Spiel, verbunden mit dem
	/// Verkabelungswerkzeug: erster Schalter = heben/senken, zweiter Schalter = gekuppelt (an), Ausschalten entkuppelt.
	/// Der rote Lösehebel an der Kupplung lässt sich auch direkt anklicken.
	/// </summary>
	public sealed class ShuntingCouplerGadget : GadgetBase
	{
		private const string KeyLowered = "sc_lowered", KeyLift = "sc_lift", KeyRelease = "sc_release", KeyOpen = "sc_open";

		private CouplerUnit unit = null!;
		private CouplerVisual visual = null!;
		private GadgetSwitch? liftSwitch, releaseSwitch;
		private int savedLift, savedRelease;
		private bool forcedRemoval;
		private int pendingBreak;
		private bool shownCoupled, syncPending;
		private bool? liftValue;						// zuletzt ausgeführte Stellung des Hebe-Schalters
		private bool movedBySwitch, liftSyncPending;

		// Mehrere Kupplungen können am selben Schalter hängen, z. B. vorn und hinten
		private static readonly System.Collections.Generic.List<ShuntingCouplerGadget> wired = new(), lifted = new();
		private static GadgetSwitch? syncing;			// dieser Schalter wird gerade von der Mod umgestellt
		private string message = "";
		private float messageUntil;

		protected override void Awake()
		{
			visual = GetComponentInChildren<CouplerVisual>(true);
			unit = GetComponent<CouplerUnit>();
			unit.Broken += mode => pendingBreak = mode;
			unit.Moved += () => liftSyncPending |= !movedBySwitch;
			RegisterWireLink<GadgetSwitch>(OnSwitchWired, OnSwitchUnwired, true);
			base.Awake();
		}

		// ---- Anbau / Abbau ----
		protected override void OnAfterLinked()
		{
			base.OnAfterLinked();
			var car = TrainCar;
			if (car == null)
			{
				ModLog.Warning("Rangierkupplung ist nicht an einem Fahrzeug montiert");
				return;
			}
			unit.Attach(car, Mount.Nearest(car, transform.localPosition), visual, false);
		}

		protected override void OnBeforeUnlinked()
		{
			base.OnBeforeUnlinked();		// löst zuerst die Kabel
			unit.Detach();
			savedLift = savedRelease = 0;
		}

		/// <summary>Solange ein Fahrzeug dranhängt, kann die Kupplung nicht abgebaut werden.</summary>
		public override GadgetRemovalMethod GetValidRemovalMethodsMask()
		{
			if (!forcedRemoval && unit != null && unit.Holding)
				return GadgetRemovalMethod.None;
			return base.GetValidRemovalMethodsMask();
		}

		public override GadgetItem ForceRemove(bool reparentToTrainCar = true)
		{
			forcedRemoval = true;
			try { return base.ForceRemove(reparentToTrainCar); }
			finally { forcedRemoval = false; }
		}

		/// <summary>Falsch benutzt: fällt als Gegenstand ins Gleis (1) oder ist weg (2).</summary>
		private void BreakOff(int mode)
		{
			var car = TrainCar;
			if (car == null)
				return;
			Vector3 speed = car.rb != null ? car.rb.velocity : Vector3.zero;
			Vector3 pos = transform.position;
			Quaternion rot = transform.rotation;
			var audio = SingletonBehaviour<AudioManager>.Instance;
			if (audio != null && audio.collisionClips != null && audio.collisionClips.Length > 0)
				AudioSource.PlayClipAtPoint(audio.collisionClips[Random.Range(0, audio.collisionClips.Length)], pos);

			var item = ForceRemove(false);
			if (item == null)
				return;
			if (mode == 2)
			{
				SingletonBehaviour<Inventory>.Instance.DestroyItem(item.gameObject);
				return;
			}
			item.transform.SetPositionAndRotation(pos + rot * ShopItem.ModelCenter, rot);
			var rb = item.Item != null ? item.Item.ItemRigidbody : null;
			if (rb != null)
				rb.velocity = speed;
		}

		// ---- Schalter ----
		private void OnSwitchWired(GadgetSwitch sw)
		{
			bool wantsRelease = liftSwitch != null || (savedRelease != 0 && sw.UID == savedRelease);
			if (!wantsRelease)
			{
				liftSwitch = sw;
				liftValue = null;
				lifted.RemoveAll(g => g == null);		// Reste einer früheren Welt
				lifted.Add(this);
				savedLift = sw.UID;
				sw.OnOutputValueUpdated += OnLiftSwitch;
				OnLiftSwitch(sw);
				Show(UiText.WiredLift);
			}
			else if (releaseSwitch == null)
			{
				releaseSwitch = sw;
				wired.RemoveAll(g => g == null);		// Reste einer früheren Welt
				wired.Add(this);
				savedRelease = sw.UID;
				sw.OnOutputValueUpdated += OnReleaseSwitch;
				syncPending = true;
				Show(UiText.WiredRelease);
			}
			else
			{
				Show(UiText.WiredNone);
			}
		}

		private void OnSwitchUnwired(GadgetSwitch sw)
		{
			if (sw == liftSwitch)
			{
				sw.OnOutputValueUpdated -= OnLiftSwitch;
				liftSwitch = null;
				lifted.Remove(this);
				savedLift = 0;
			}
			else if (sw == releaseSwitch)
			{
				sw.OnOutputValueUpdated -= OnReleaseSwitch;
				releaseSwitch = null;
				wired.Remove(this);
				savedRelease = 0;
			}
		}

		private void OnLiftSwitch(GadgetSwitch sw)
		{
			// ohne Strom bleibt die Stellung, wie sie ist; beim Laden gilt der gespeicherte Stand
			if (!WorldStreamingInit.IsLoaded)
			{
				liftValue = sw.RawOutputValue > 0.5f;
				return;
			}
			if (!sw.PowerState)
				return;
			bool lower = sw.OutputValueOf(this) > 0.5f;
			if (liftValue == lower)
				return;			// nur Strom kam wieder oder die Mod hat den Schalter nachgestellt
			liftValue = lower;
			movedBySwitch = true;
			try { unit.SetLowered(lower, true); }
			finally { movedBySwitch = false; }
		}

		/// <summary>Per Fernsteuerung bewegt: Hebe-Schalter zeigt an, ob mindestens eine seiner Kupplungen unten ist.</summary>
		private void SyncLiftSwitch()
		{
			if (!liftSyncPending || !WorldStreamingInit.IsLoaded)
				return;
			liftSyncPending = false;
			var sw = liftSwitch;
			if (sw == null || sw is AlternatingController)
				return;
			bool lowered = false;
			foreach (var g in lifted)
				lowered |= g != null && g.liftSwitch == sw && g.unit.Lowered;
			foreach (var g in lifted)
				if (g != null && g.liftSwitch == sw)
					g.liftValue = lowered;		// bewegt dadurch keine weitere Kupplung
			if (sw.RawOutputValue > 0.5f == lowered)
				return;
			SetSwitch(sw, lowered);
			ModLog.Info("Hebe-Schalter auf " + (lowered ? "An" : "Aus") + " gestellt");
		}

		private static void SetSwitch(GadgetSwitch sw, bool on)
		{
			syncing = sw;
			try
			{
				sw.SetOutputValue(on ? 1f : 0f);
				// sichtbaren Hebel mitnehmen, so macht es auch das HUD des Spiels
				foreach (var lod in sw.LODObjects)
					if (lod is GadgetSwitchLOD knob && knob.controlKnobControl != null)
						knob.SyncControls();
			}
			finally { syncing = null; }
		}

		// Zweiter Schalter = Zustand: an, solange mindestens eine der angeschlossenen Kupplungen einen Wagen hält.
		// Ausschalten löst alle, die an ihm hängen (jede bekommt das Ereignis selbst).
		// Einschalten von Hand bewirkt nichts, er springt dann wieder auf Aus.
		private bool Coupled => unit.Holding && !unit.IsOpen;

		private static bool AnyCoupled(GadgetSwitch sw)
		{
			foreach (var g in wired)
				if (g != null && g.releaseSwitch == sw && g.Coupled)
					return true;
			return false;
		}

		private void OnReleaseSwitch(GadgetSwitch sw)
		{
			if (syncing == sw)
				return;
			if (sw.RawOutputValue <= 0.5f && Coupled && sw.PowerState && WorldStreamingInit.IsLoaded)
				unit.Open(true);
			syncPending = true;
		}

		/// <summary>Stellt den Schalter auf den echten Zustand, nach jeder Änderung und jeder Betätigung.</summary>
		private void SyncReleaseSwitch()
		{
			var sw = releaseSwitch;
			if (sw == null || !WorldStreamingInit.IsLoaded)
				return;
			bool coupled = AnyCoupled(sw);
			if (coupled == shownCoupled && !syncPending)
				return;
			shownCoupled = coupled;
			syncPending = false;
			if (sw is AlternatingController || sw.RawOutputValue > 0.5f == coupled)
				return;
			SetSwitch(sw, coupled);
			ModLog.Info("Kuppel-Schalter auf " + (coupled ? "An" : "Aus") + " gestellt");
		}

		// ---- Hinweis nach dem Verkabeln ----
		private void Show(string text)
		{
			if (!WorldStreamingInit.IsLoaded)
				return;
			message = text;
			messageUntil = Time.time + 5f;
		}

		private void Update()
		{
			if (pendingBreak != 0)
			{
				int mode = pendingBreak;
				pendingBreak = 0;
				BreakOff(mode);
				return;
			}
			SyncLiftSwitch();
			SyncReleaseSwitch();
			if (Time.time < messageUntil && !VRManager.IsVREnabled())
				SingletonBehaviour<InteractionTextControllerNonVr>.Instance.DisplayText(message);
		}

		// ---- Spielstand ----
		public override void SaveDataRequested(JObject dst)
		{
			dst.SetBool(KeyLowered, unit.Lowered);
			dst.SetBool(KeyOpen, unit.IsOpen);
			dst.SetInt(KeyLift, liftSwitch != null ? liftSwitch.UID : 0);
			dst.SetInt(KeyRelease, releaseSwitch != null ? releaseSwitch.UID : 0);
			base.SaveDataRequested(dst);
		}

		public override void SaveDataLoaded(JObject src)
		{
			// vor base: dort werden die Kabel wiederhergestellt
			savedLift = src.GetInt(KeyLift) ?? 0;
			savedRelease = src.GetInt(KeyRelease) ?? 0;
			bool lowered = src.GetBool(KeyLowered) ?? false;
			if (unit.Car != null)
				unit.Restore(lowered, src.GetBool(KeyOpen) ?? false);
			base.SaveDataLoaded(src);
		}
	}
}
