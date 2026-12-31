//FILE:		LeverButton.cs

using System.Collections.Generic;
using DV;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>Macht den roten Lösehebel zu einem normalen Druckknopf des Spiels (Maus und VR).</summary>
	internal static class LeverButton
	{
		/// <summary>Nur aufrufen, solange das Modell inaktiv ist – der Knopf startet in Awake.</summary>
		public static void Add(CouplerVisual visual)
		{
			GameObject lever = visual.Lever.gameObject;
			lever.layer = (int)Layers.DVLayer.Interactable;
			var box = lever.AddComponent<BoxCollider>();
			box.center = new Vector3(0f, 0.012f, -0.075f);
			box.size = new Vector3(0.06f, 0.06f, 0.22f);

			var tag = lever.AddComponent<HighlightTag>();
			tag.renderers = new List<Renderer> { lever.transform.GetChild(0).GetComponent<Renderer>() };		// LOD0

			var button = lever.AddComponent<DV.CabControls.Spec.Button>();
			button.colliderGameObjects = new[] { lever };
			button.createRigidbody = false;
			button.useJoints = false;
			button.isToggle = false;
			button.pushLocalOffset = Vector3.zero;
		}
	}
}
