//FILE:		HoseRope.cs

using System;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// Seilsimulation des Spiralschlauchs (Verlet) samt Netz. Rechnet im Raum des Modells
	/// (Nullpunkt = Hauptbolzen, +Z vorn, +Y oben). Reine Rechnung, ohne Unity-Objekte.
	/// </summary>
	public sealed class HoseRope
	{
		public const int Nodes = 20, Samples = 176, Ring = 6;

		private const float RestLength = 0.80f, WireRadius = 0.0055f, CoilRadius = 0.032f, Stub = 0.035f;
		private const float CoilFrom = 0.13f, CoilTo = 0.87f, Turns = 11f, Margin = 0.036f;
		private const float Step = 1f / 60f, Damping = 0.965f;
		private const int Iterations = 14;

		private readonly Vector3[] p = new Vector3[Nodes], old = new Vector3[Nodes], line = new Vector3[Samples + 1];
		public readonly Vector3[] Vertices = new Vector3[(Samples + 1) * Ring], Normals = new Vector3[(Samples + 1) * Ring];
		public readonly Vector4[] Tangents = new Vector4[(Samples + 1) * Ring];

		private float rest;			// aufgelaufene Zeit
		private float quiet;		// Sekunden ohne Bewegung
		private Vector3 lastEnd, lastShaft;
		private bool started;

		/// <summary>Lage der festen Teile, die der Schlauch nicht durchdringen soll.</summary>
		public struct Pose
		{
			public Vector3 Start, StartDir, End, EndDir;
			public Vector3 ShaftDir, ShaftDown;
		}

		public static int[] Triangles()
		{
			var t = new int[Samples * Ring * 6];
			int k = 0;
			for (int s = 0; s < Samples; s++)
				for (int r = 0; r < Ring; r++)
				{
					int a = s * Ring + r, b = s * Ring + (r + 1) % Ring, c = a + Ring, d = b + Ring;
					t[k++] = a; t[k++] = b; t[k++] = c;
					t[k++] = b; t[k++] = d; t[k++] = c;
				}
			return t;
		}

		/// <summary>Ruhelage ohne Animation, für Gegenstand, Regal und ersten Anbau.</summary>
		public void Settle(in Pose pose, Vector3 gravity)
		{
			Begin(pose);
			for (int i = 0; i < 400; i++)
				Simulate(pose, gravity, 0.93f);
			Array.Copy(p, old, Nodes);
			BuildMesh();
		}

		/// <returns>true, wenn sich das Netz geändert hat</returns>
		public bool Advance(in Pose pose, Vector3 gravity, Vector3 inertia, float dt)
		{
			if (!started)
			{
				Settle(pose, gravity);
				return true;
			}
			bool moved = (pose.End - lastEnd).sqrMagnitude > 1e-8f || (pose.ShaftDir - lastShaft).sqrMagnitude > 1e-8f || inertia.sqrMagnitude > 0.04f;
			lastEnd = pose.End;
			lastShaft = pose.ShaftDir;
			if (moved)
				quiet = 0f;
			else if (quiet > 1f)
				return false;		// schläft

			rest = Mathf.Min(rest + dt, Step * 4f);
			if (rest < Step)
				return false;
			float fastest = 0f;
			while (rest >= Step)
			{
				rest -= Step;
				fastest = Simulate(pose, gravity + inertia, Damping);
			}
			quiet = fastest < 0.00025f ? quiet + dt : 0f;
			BuildMesh();
			return true;
		}

		private void Begin(in Pose pose)
		{
			started = true;
			lastEnd = pose.End;
			lastShaft = pose.ShaftDir;
			Vector3 a = pose.Start + pose.StartDir * 0.12f + Vector3.forward * 0.15f, b = pose.End + pose.EndDir * 0.15f;
			for (int i = 0; i < Nodes; i++)
			{
				float t = i / (Nodes - 1f), u = 1f - t;
				p[i] = old[i] = pose.Start * (u * u * u) + a * (3f * t * u * u) + b * (3f * t * t * u) + pose.End * (t * t * t);
			}
		}

		private float Simulate(in Pose pose, Vector3 force, float damping)
		{
			float fastest = 0f;
			for (int i = 2; i < Nodes - 2; i++)
			{
				Vector3 v = (p[i] - old[i]) * damping;
				float m = v.magnitude;
				if (m > 0.12f)
					v *= 0.12f / m;
				fastest = Mathf.Max(fastest, m);
				old[i] = p[i];
				p[i] += v + force * (Step * Step);
			}
			p[0] = pose.Start;
			p[1] = pose.Start + pose.StartDir * Stub;
			p[Nodes - 1] = pose.End;
			p[Nodes - 2] = pose.End + pose.EndDir * Stub;

			const float seg = (RestLength - 2f * Stub) / (Nodes - 3);
			for (int n = 0; n < Iterations; n++)
			{
				for (int i = 1; i < Nodes - 2; i++)
				{
					Vector3 d = p[i + 1] - p[i];
					float l = d.magnitude;
					if (l < 1e-6f)
						continue;
					float wa = i == 1 ? 0f : 1f, wb = i + 1 == Nodes - 2 ? 0f : 1f;
					Vector3 c = d * ((l - seg) / l / (wa + wb));
					p[i] += c * wa;
					p[i + 1] -= c * wb;
				}
				// leichte Biegesteifigkeit: der Schlauch knickt nicht
				for (int i = 2; i < Nodes - 2; i++)
					p[i] += ((p[i - 1] + p[i + 1]) * 0.5f - p[i]) * 0.06f;
				for (int i = 2; i < Nodes - 2; i++)
					Collide(ref p[i], pose);
			}
			return fastest;
		}

		private static void Collide(ref Vector3 q, in Pose pose)
		{
			Box(ref q, 0.085f, -0.68f, -0.42f, 0.165f);		// Druckluftzylinder
			Box(ref q, 0.185f, -0.44f, 0.10f, 0.165f);		// Rahmen, Federn, Haken

			// Schaft als Kapsel
			float s = Mathf.Clamp(Vector3.Dot(q, pose.ShaftDir), 0.12f, 0.66f);
			Vector3 d = q - pose.ShaftDir * s;
			float l = d.magnitude;
			const float r = 0.095f + Margin;
			if (l < r)
				q = pose.ShaftDir * s + (l > 1e-4f ? d / l : pose.ShaftDown) * r;
		}

		private static void Box(ref Vector3 q, float halfX, float y0, float y1, float front)
		{
			float x = halfX + Margin, z = front + Margin;
			if (q.y < y0 || q.y > y1 || Mathf.Abs(q.x) > x || q.z > z || q.z < -0.3f)
				return;
			float toFront = z - q.z, toSide = x - Mathf.Abs(q.x);
			if (toFront < toSide || toFront < 0.08f)
				q.z = z;
			else
				q.x = q.x >= 0f ? x : -x;
		}

		private void BuildMesh()
		{
			float length = 0f;
			for (int s = 0; s <= Samples; s++)
			{
				float f = s / (float)Samples * (Nodes - 1);
				int i = Mathf.Min((int)f, Nodes - 2);
				float t = f - i;
				Vector3 a = p[Mathf.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Mathf.Min(i + 2, Nodes - 1)];
				line[s] = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
				if (s > 0)
					length += (line[s] - line[s - 1]).magnitude;
			}

			// gestreckte Wendel wird dünner, der Draht bleibt gleich lang
			float turn0 = RestLength * (CoilTo - CoilFrom) / Turns, turn = length * (CoilTo - CoilFrom) / Turns;
			float wire = 4f * Mathf.PI * Mathf.PI * CoilRadius * CoilRadius + turn0 * turn0;
			float radius = Mathf.Sqrt(Mathf.Max(0.0002f, wire - turn * turn)) / (2f * Mathf.PI);

			Vector3 side = Vector3.zero;
			for (int s = 0; s <= Samples; s++)
			{
				Vector3 dir = (line[Mathf.Min(s + 1, Samples)] - line[Mathf.Max(s - 1, 0)]).normalized;
				if (s == 0)
					side = Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right;
				side = (side - dir * Vector3.Dot(side, dir)).normalized;
				Vector3 up = Vector3.Cross(dir, side);
				float t = s / (float)Samples;
				float w = Mathf.Clamp01((t - CoilFrom) / 0.07f) * Mathf.Clamp01((CoilTo - t) / 0.07f);
				w = w * w * (3f - 2f * w);
				float angle = 2f * Mathf.PI * Turns * (t - CoilFrom) / (CoilTo - CoilFrom);
				wirePath[s] = line[s] + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (radius * w);
			}

			side = Vector3.zero;
			for (int s = 0; s <= Samples; s++)
			{
				Vector3 dir = (wirePath[Mathf.Min(s + 1, Samples)] - wirePath[Mathf.Max(s - 1, 0)]).normalized;
				if (s == 0)
					side = Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right;
				side = (side - dir * Vector3.Dot(side, dir)).normalized;
				Vector3 up = Vector3.Cross(dir, side);
				for (int r = 0; r < Ring; r++)
				{
					int k = s * Ring + r;
					Vector3 n = side * Cos[r] + up * Sin[r];
					Normals[k] = n;
					Vertices[k] = wirePath[s] + n * WireRadius;
					Tangents[k] = new Vector4(dir.x, dir.y, dir.z, 1f);
				}
			}
		}

		private readonly Vector3[] wirePath = new Vector3[Samples + 1];
		private static readonly float[] Cos = Table(true), Sin = Table(false);

		private static float[] Table(bool cos)
		{
			var t = new float[Ring];
			for (int r = 0; r < Ring; r++)
				t[r] = cos ? Mathf.Cos(2f * Mathf.PI * r / Ring) : Mathf.Sin(2f * Mathf.PI * r / Ring);
			return t;
		}
	}
}
