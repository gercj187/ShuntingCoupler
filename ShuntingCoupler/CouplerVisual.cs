//FILE:		CouplerVisual.cs

using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// Bewegt das Modell: Winkel (0 = gesenkt, 90 = oben), Schwenk zur Seite, Klauen/Lösehebel,
	/// Federweg des Kopfs und den Spiralschlauch.
	/// </summary>
	public sealed class CouplerVisual : MonoBehaviour
	{
		/// <summary>Klauenwinkel. Geschlossen liegen die Spitzen am Schaft des Wagenhakens an.</summary>
		private const float JawClosed = -12f, JawOpen = 31f;

		public const string HoseName = "Schlauch";

		private const float LugF = 0.10f, LugZ = -0.05f, LinkSqr = 0.04f, CrossF = 0.08f;
		private static readonly Vector3 HoseStart = new(0.10f, -0.485f, 0.10f), HoseEnd = new(0.03f, -0.234f, 0.745f);

		private Transform? shaft;
		private Transform head = null!, cross = null!, links = null!, clawL = null!, clawR = null!, lever = null!;
		private HoseRope? rope;
		private Mesh? hoseMesh;
		private float lastAngle = -999f, lastJaw = -999f;

		public Transform Lever
		{
			get
			{
				Setup();
				return lever;
			}
		}

		private void Setup()
		{
			if (shaft != null)
				return;
			Transform r = transform;
			shaft = r.Find("Schaft");
			cross = r.Find("Querhaupt");
			links = cross.Find("Laschen");
			head = shaft.Find("Kopf");
			clawL = head.Find("Klaue_L");
			clawR = head.Find("Klaue_R");
			lever = head.Find("Loesehebel");
		}

		/// <param name="spring">Federweg des Kopfs in m, + = ausgezogen, - = eingedrückt</param>
		public void SetPose(float angle, float jaw, float yaw, float spring)
		{
			Setup();
			transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
			head.localPosition = new Vector3(0f, 0f, spring);

			if (Mathf.Abs(jaw - lastJaw) > 0.0005f)
			{
				lastJaw = jaw;
				float open = Mathf.Lerp(JawClosed, JawOpen, jaw);
				clawL.localRotation = Quaternion.Euler(0f, Mathf.Sign(clawL.localPosition.x) * open, 0f);
				clawR.localRotation = Quaternion.Euler(0f, Mathf.Sign(clawR.localPosition.x) * open, 0f);
				lever.localRotation = Quaternion.Euler(38f * jaw, 0f, 0f);
			}
			if (Mathf.Abs(angle - lastAngle) < 0.001f)
				return;
			lastAngle = angle;

			float t = angle * Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t);
			float d = LugF * c - LugZ * s - CrossF;
			float rest = Mathf.Sqrt(LinkSqr - d * d);
			shaft!.localRotation = Quaternion.Euler(-angle, 0f, 0f);
			cross.localPosition = new Vector3(0f, LugF * s + LugZ * c - rest, CrossF);
			links.localRotation = Quaternion.Euler(Mathf.Atan2(d, rest) * Mathf.Rad2Deg, 0f, 0f);
		}

		/// <param name="accel">Beschleunigung des Fahrzeugs (Welt, m/s²) – der Schlauch schwingt entgegen</param>
		public void UpdateHose(float dt, Vector3 accel)
		{
			Setup();
			Vector3 gravity = transform.InverseTransformDirection(Vector3.down) * 9.81f;
			rope ??= new HoseRope();
			if (rope.Advance(HosePose(), gravity, -transform.InverseTransformDirection(accel), dt))
				Upload();
		}

		/// <summary>Einmalig festes Netz (Gegenstand, Regal) bzw. Neustart nach einem Sprung der Stellung.</summary>
		public void SettleHose(Vector3 localGravity)
		{
			Setup();
			rope ??= new HoseRope();
			rope.Settle(HosePose(), localGravity);
			Upload();
		}

		private HoseRope.Pose HosePose() => new()
		{
			Start = HoseStart,
			StartDir = Vector3.right,
			// alles relativ zum Modell gerechnet: Weltkoordinaten sind weit draußen zu ungenau, der Schlauch würde zittern
			End = shaft!.localPosition + shaft.localRotation * (head.localPosition + HoseEnd),
			EndDir = shaft.localRotation * Vector3.down,
			ShaftDir = shaft.localRotation * Vector3.forward,
			ShaftDown = shaft.localRotation * Vector3.down,
		};

		private void Upload()
		{
			if (hoseMesh == null)
			{
				hoseMesh = CouplerModel.NewHoseMesh(rope!);
				transform.Find(HoseName).GetComponent<MeshFilter>().sharedMesh = hoseMesh;
				return;
			}
			hoseMesh.vertices = rope!.Vertices;
			hoseMesh.normals = rope.Normals;
			hoseMesh.tangents = rope.Tangents;
		}

		/// <summary>Festes Netz dauerhaft behalten (Vorlagen, deren Kopien dasselbe Netz nutzen).</summary>
		public void KeepHoseMesh() => hoseMesh = null;

		private void OnDestroy()
		{
			if (hoseMesh != null)
				Destroy(hoseMesh);
		}
	}
}
