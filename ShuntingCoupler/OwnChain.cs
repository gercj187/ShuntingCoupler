//FILE:		OwnChain.cs

using System;
using System.Collections.Generic;
using System.Text;
using RootMotion.FinalIK;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>
	/// Schraubenkupplung der Lok: blendet nur die Kette aus, der Zughaken der Lok bleibt sichtbar.
	/// Der Haken ist der Teil, an dem der Einhängepunkt (ownAttachPoint) sitzt, die Kette hängt an den IK-Gliedern.
	/// </summary>
	internal static class OwnChain
	{
		private static readonly HashSet<string> logged = new();

		public static void Hide(ChainCouplerInteraction chain, bool hide, string who)
		{
			var hooks = new HashSet<Renderer>();
			var all = chain.GetComponentsInChildren<Renderer>(true);
			FindHooks(chain, all, hooks);

			foreach (var r in all)
				if (r.GetComponent<ChainCouplerVisibilityOptimizer>() == null)
					r.forceRenderingOff = hide && !hooks.Contains(r);
			SetColliders(chain.knob, !hide);
			SetColliders(chain.screwButton, !hide);

			if (hide)
				LogParts(chain, all, hooks, who);
		}

		/// <summary>Gesperrter Haken: Das Spiel findet ihn nicht mehr als Ziel für die Kuppelkette eines Wagens.</summary>
		public static void BlockHook(ChainCouplerInteraction chain, bool block)
		{
			if (chain.ownAttachPoint == null)
				return;
			foreach (var c in chain.ownAttachPoint.GetComponentsInChildren<Collider>(true))
				c.enabled = !block;
		}

		private static void FindHooks(ChainCouplerInteraction chain, Renderer[] all, HashSet<Renderer> hooks)
		{
			// 1. dem Namen nach
			foreach (var r in all)
				if (r.name.IndexOf("hook", StringComparison.OrdinalIgnoreCase) >= 0)
					hooks.Add(r);
			if (hooks.Count > 0)
				return;

			if (chain.ownAttachPoint == null)
				return;
			Transform attach = chain.ownAttachPoint.transform;

			// 2. das Teil, an dem der Einhängepunkt sitzt
			for (Transform t = attach; t != null && t != chain.transform; t = t.parent)
				if (t.TryGetComponent<Renderer>(out var r))
					hooks.Add(r);
			if (hooks.Count > 0)
				return;

			// 3. alles neben dem Einhängepunkt, was nicht an einem Kettenglied hängt
			var links = new List<Transform>();
			AddBones(links, chain.draggingIK != null ? chain.draggingIK.solver : null, attach);
			AddBones(links, chain.attachedIK != null ? chain.attachedIK.solver : null, attach);
			if (attach.parent == null || attach.parent == chain.transform)
				return;
			foreach (var r in attach.parent.GetComponentsInChildren<Renderer>(true))
			{
				bool link = false;
				foreach (var l in links)
					link |= r.transform.IsChildOf(l);
				if (!link)
					hooks.Add(r);
			}
		}

		private static void AddBones(List<Transform> list, IKSolverHeuristic? solver, Transform attach)
		{
			if (solver?.bones == null)
				return;
			foreach (var b in solver.bones)
				if (b?.transform != null && !attach.IsChildOf(b.transform))
					list.Add(b.transform);
		}

		/// <summary>Einmal je Aufbau: was als Haken und was als Kette erkannt wurde.</summary>
		private static void LogParts(ChainCouplerInteraction chain, Renderer[] all, HashSet<Renderer> hooks, string who)
		{
			var sb = new StringBuilder();
			foreach (var r in all)
			{
				string path = r.name;
				for (Transform t = r.transform.parent; t != null && t != chain.transform; t = t.parent)
					path = t.name + "/" + path;
				sb.Append("\n    ").Append(hooks.Contains(r) ? "Haken  " : "Kette  ").Append(r.GetType().Name).Append("  ").Append(path);
			}
			if (!logged.Add(sb.ToString()))
				return;
			string text = "Schraubenkupplung (" + who + "), Teile:" + sb;
			if (hooks.Count == 0)
				ModLog.Warning("Zughaken nicht erkannt, " + text);
			else
				ModLog.Info(text);
		}

		private static void SetColliders(GameObject? go, bool on)
		{
			if (go == null)
				return;
			foreach (var c in go.GetComponentsInChildren<Collider>(true))
				c.enabled = on;
		}
	}
}
