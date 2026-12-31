//FILE:		Mount.cs

using DV;
using DV.CabControls;
using DV.Customization.Gadgets;
using DV.ThingTypes;
using DV.Utils;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>Lage der Rangierkupplung am Fahrzeugende (relativ zu TrainCar.interior).</summary>
	internal static class Mount
	{
		// Einhängepunkt im Hakenmaul relativ zum Hauptbolzen des Modells
		public const float ThroatForward = 0.075f, ThroatUp = 0.02f;
		/// <summary>Fester Versatz des Modells am Haken (seitlich, hoch, vor), im Spiel ermittelt.</summary>
		public static readonly Vector3 Offset = new(0f, 0.05f, -0.05f);
		public static readonly Vector3 Throat = new(0f, ThroatUp, ThroatForward);

		public static void GetPose(TrainCar car, Coupler coupler, out Vector3 pos, out Quaternion rot)
		{
			Vector3 c = car.transform.InverseTransformPoint(coupler.transform.position);
			rot = Quaternion.Inverse(car.transform.rotation) * coupler.transform.rotation;
			Vector3 fwd = rot * Vector3.forward;

			pos = GetHook(car, coupler, out Vector3 hook)
				? new Vector3(0f, hook.y - ThroatUp, hook.z) - fwd * ThroatForward
				: c - fwd * 0.45f;
			pos.x = 0f;
		}

		/// <summary>Einhängepunkt im Zughaken relativ zum Fahrzeug. false = geschätzt.</summary>
		public static bool GetHook(TrainCar car, Coupler coupler, out Vector3 hook)
		{
			Vector3 c = car.transform.InverseTransformPoint(coupler.transform.position);
			Vector3 fwd = Quaternion.Inverse(car.transform.rotation) * coupler.transform.forward;
			var chain = coupler.ChainScript;
			if (chain != null && chain.ownAttachPoint != null && car.interior != null)
			{
				hook = car.interior.InverseTransformPoint(chain.ownAttachPoint.transform.position);
				float behind = Vector3.Dot(c - hook, fwd);
				if (Mathf.Abs(hook.y - c.y) < 0.3f && behind > 0f && behind < 0.9f)
					return true;
			}
			hook = c - fwd * 0.38f;
			return false;
		}

		public static Coupler Nearest(TrainCar car, Vector3 localPos)
		{
			Vector3 f = car.transform.InverseTransformPoint(car.frontCoupler.transform.position);
			Vector3 r = car.transform.InverseTransformPoint(car.rearCoupler.transform.position);
			return (f - localPos).sqrMagnitude <= (r - localPos).sqrMagnitude ? car.frontCoupler : car.rearCoupler;
		}
	}

	/// <summary>
	/// Sitzt am Gegenstand: ersetzt die freie Platzierung durch Einrasten am Zughaken einer Lok.
	/// Nutzt die dafür vorgesehene Funktion des Spiels (GadgetPlacingContext.SetupCustomRaycasting).
	/// </summary>
	public sealed class CouplerPlacement : MonoBehaviour
	{
		private const float SnapDistance = 1.6f;
		private const float HandScale = 0.4f;		// nur in der Hand kleiner, sonst verdeckt sie die Sicht

		private GadgetItem item = null!;
		private TrainCar? car;
		private Vector3 pos;
		private Quaternion rot;

		private void Start()
		{
			item = GetComponent<GadgetItem>();
			LayerMask mask = (Layers.DVLayerMask.Default | Layers.DVLayerMask.Terrain | Layers.DVLayerMask.Interactable
				| Layers.DVLayerMask.Gadget_Mesh_Placing | Layers.DVLayerMask.Train_Big_Collider | Layers.DVLayerMask.Train_Walkable).ToLayerMask();
			item.context.SetupCustomRaycasting(mask, _ => true, Preview, Place);

			model = transform.Find(ShopItem.ModelNode);
			var b = GetComponent<ItemBase>();
			if (b == null || model == null)
				return;
			b.Grabbed += _ => SetScale(HandScale);
			b.Ungrabbed += _ =>
			{
				SetScale(1f);
				liftOut = true;
			};
			if (b.ItemRigidbody != null)
				b.ItemRigidbody.maxDepenetrationVelocity = 2f;		// springt beim Ablegen nicht weg
			itemBase = b;
			SetScale(b.IsGrabbed() ? HandScale : 1f);
		}

		private Transform? model;
		private ItemBase? itemBase;
		private bool liftOut;

		/// <summary>Beim Ablegen wächst sie wieder auf Originalgröße: aus dem Boden heben, statt halb darin zu stecken.</summary>
		private void FixedUpdate()
		{
			if (!liftOut)
				return;
			liftOut = false;
			var rb = itemBase != null ? itemBase.ItemRigidbody : null;
			if (rb == null || model == null || itemBase!.IsGrabbed())
				return;
			Physics.SyncTransforms();
			var box = new Bounds(transform.position, Vector3.zero);
			foreach (var c in model.GetComponents<Collider>())
				box.Encapsulate(c.bounds);

			int mask = (Layers.DVLayerMask.Default | Layers.DVLayerMask.Terrain | Layers.DVLayerMask.Train_Walkable | Layers.DVLayerMask.Train_Interior).ToLayerMask();
			float top = transform.position.y + 0.1f, up = 0f;
			for (int i = 0; i < 5; i++)
			{
				float x = i == 0 ? transform.position.x : (i & 1) == 0 ? box.min.x : box.max.x;
				float z = i == 0 ? transform.position.z : i < 3 ? box.min.z : box.max.z;
				if (Physics.Raycast(new Vector3(x, top, z), Vector3.down, out var hit, top - box.min.y, mask, QueryTriggerInteraction.Ignore))
					up = Mathf.Max(up, hit.point.y - box.min.y);
			}
			if (up > 0f)
				rb.position = transform.position += Vector3.up * (up + 0.02f);
		}

		private void SetScale(float scale)
		{
			if (model == null)
				return;
			model.localScale = Vector3.one * scale;
			model.localPosition = -ShopItem.ModelCenter * scale;
		}

		// Immer true: sonst würde das Spiel die Kupplung frei an jede Wand setzen
		private bool Preview(RaycastHitDV hit, out GadgetBase gadget, out Vector3 position, out Quaternion rotation, out Color color)
		{
			gadget = null!;
			color = GadgetSystemUtility.COLOR_HIGHLIGHT_BAD;
			position = hit.point + hit.normal * 0.4f;
			rotation = Quaternion.identity;
			car = null;

			TrainCar target = TrainCar.Resolve(hit.collider.gameObject);
			if (target == null || target.interior == null || target.Customization == null || !CarTypes.IsLocomotive(target.carLivery))
			{
				Hint(UiText.HintNoLoco);
				return true;
			}
			if (!Locos.IsAllowed(target.carLivery))
			{
				Hint(UiText.HintNotAllowed);
				return true;
			}
			Coupler coupler = Mount.Nearest(target, target.transform.InverseTransformPoint(hit.point));
			if ((coupler.transform.position - hit.point).magnitude > SnapDistance)
			{
				Hint(UiText.HintPlace);
				return true;
			}

			Mount.GetPose(target, coupler, out pos, out rot);
			position = target.interior.TransformPoint(pos);
			rotation = target.interior.rotation * rot;
			if (PlayerManager.Car != null)
				position += PlayerManager.Car.GetNextInteriorPositionOffset();

			if (CouplerUnit.Find(target, coupler == target.frontCoupler) != null)
				Hint(UiText.HintOccupied);
			else if (coupler.IsCoupled())
				Hint(UiText.HintCoupled);
			else
			{
				car = target;
				color = GadgetSystemUtility.COLOR_HIGHLIGHT_GOOD;
			}
			return true;
		}

		private GadgetBase? Place(RaycastHitDV hit, Vector3 position, Quaternion rotation)
		{
			if (car == null)
				return null;
			var gadget = GadgetItem.Place(car.Customization, pos, rot, item);
			gadget.PlayPlaceSound();
			return gadget;
		}

		private static void Hint(string text)
		{
			if (!VRManager.IsVREnabled())
				SingletonBehaviour<InteractionTextControllerNonVr>.Instance.DisplayText(text);
		}
	}
}
