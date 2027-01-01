//FILE:		CouplerModel.cs

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShuntingCoupler
{
	/// <summary>
	/// 3D-Modell aus Assets\model.bin + PNG-Texturen. Kein AssetBundle, kein eigener Shader (Unity "Standard").
	/// Nullpunkt = Hauptbolzen im Zughaken, +Z = nach vorn, +Y = oben.
	/// </summary>
	internal static class CouplerModel
	{
		private sealed class Part
		{
			public string Name = "", Parent = "";
			public Vector3 Position;
			public readonly Mesh[] Lod = new Mesh[2];
		}

		private static readonly List<Part> parts = new();
		private static Material? material;
		private static Vector2 hoseUv;		// Farbe des Schlauchs im Atlas

		public static bool Load(string modPath)
		{
			if (parts.Count > 0 && material != null)
				return true;
			string dir = Path.Combine(modPath, "Assets");
			try
			{
				parts.Clear();
				ReadModel(Path.Combine(dir, "model.bin"));
				material = MakeMaterial(dir);
				ModLog.Info("Modell geladen: " + parts.Count + " Teile, Shader " + material.shader.name);
				return true;
			}
			catch (Exception e)
			{
				parts.Clear();
				ModLog.Error("Modell konnte nicht geladen werden (" + dir + ")", e);
				return false;
			}
		}

		public static Sprite? LoadSprite(string modPath, string file)
		{
			string path = Path.Combine(modPath, "Assets", file);
			if (!File.Exists(path))
				return null;
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
			ImageConversion.LoadImage(tex, File.ReadAllBytes(path));
			var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
			sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
			return sprite;
		}

		private static void ReadModel(string path)
		{
			using var r = new BinaryReader(File.OpenRead(path), Encoding.ASCII);
			if (new string(r.ReadChars(4)) != "SCM2")
				throw new InvalidDataException("model.bin: falsches Format");
			int count = r.ReadInt32();
			for (int p = 0; p < count; p++)
			{
				var part = new Part { Name = r.ReadString(), Parent = r.ReadString(), Position = V3(r) };
				for (int l = 0; l < 2; l++)
				{
					int n = r.ReadInt32();
					var v = new Vector3[n];
					var nn = new Vector3[n];
					var uv = new Vector2[n];
					for (int i = 0; i < n; i++) v[i] = V3(r);
					for (int i = 0; i < n; i++) nn[i] = V3(r);
					for (int i = 0; i < n; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
					var tri = new int[r.ReadInt32()];
					for (int i = 0; i < tri.Length; i++) tri[i] = r.ReadInt32();

					var mesh = new Mesh { name = part.Name + "_LOD" + l, hideFlags = HideFlags.DontUnloadUnusedAsset };
					mesh.vertices = v;
					mesh.normals = nn;
					mesh.uv = uv;
					mesh.triangles = tri;
					mesh.RecalculateTangents();
					mesh.RecalculateBounds();

					part.Lod[l] = mesh;
				}
				parts.Add(part);
			}
			hoseUv = new Vector2(r.ReadSingle(), r.ReadSingle());
		}

		public static Mesh NewHoseMesh(HoseRope rope)
		{
			var mesh = new Mesh { name = "Schlauch", hideFlags = HideFlags.DontUnloadUnusedAsset };
			mesh.MarkDynamic();
			var uv = new Vector2[rope.Vertices.Length];
			for (int i = 0; i < uv.Length; i++)
				uv[i] = hoseUv;
			mesh.vertices = rope.Vertices;
			mesh.normals = rope.Normals;
			mesh.tangents = rope.Tangents;
			mesh.uv = uv;
			mesh.triangles = HoseRope.Triangles();
			mesh.bounds = new Bounds(new Vector3(0f, 0.1f, 0.4f), new Vector3(1f, 2.4f, 1.8f));
			return mesh;
		}

		private static Vector3 V3(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

		private static Texture2D Tex(string path, bool linear)
		{
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.DontUnloadUnusedAsset };
			if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path)))
				throw new InvalidDataException(Path.GetFileName(path));
			tex.anisoLevel = 4;
			tex.Compress(true);
			tex.Apply(false, true);
			return tex;
		}

		private static Material MakeMaterial(string dir)
		{
			var shader = Shader.Find("Standard") ?? throw new InvalidOperationException("Shader 'Standard' nicht gefunden");
			var m = new Material(shader) { name = "ShuntingCoupler", hideFlags = HideFlags.DontUnloadUnusedAsset };
			m.SetTexture("_MainTex", Tex(Path.Combine(dir, "albedo.png"), false));
			m.SetTexture("_BumpMap", Tex(Path.Combine(dir, "normal.png"), true));
			m.SetTexture("_MetallicGlossMap", Tex(Path.Combine(dir, "metallic.png"), true));
			m.SetTexture("_OcclusionMap", Tex(Path.Combine(dir, "occlusion.png"), true));
			m.SetFloat("_GlossMapScale", 1f);
			m.EnableKeyword("_NORMALMAP");
			m.EnableKeyword("_METALLICGLOSSMAP");
			return m;
		}

		/// <summary>Baut das Modell. Mit LODs für die montierte Kupplung, ohne für Gegenstand und Regal.</summary>
		public static GameObject Create(Transform? parent, bool withLods)
		{
			var root = new GameObject("Rangierkupplung");
			if (parent != null)
				root.transform.SetParent(parent, false);

			// Montiert ohne Schatten: Die Lok hat je Ende nur eine echte Lichtquelle, direkt über dem Zughaken.
			// Die Kupplung davor würde sonst den ganzen Lichtkegel der Scheinwerfer verdunkeln.
			var shadows = withLods ? ShadowCastingMode.Off : ShadowCastingMode.On;

			var nodes = new Dictionary<string, Transform> { ["Rangierkupplung"] = root.transform };
			var lod = new[] { new List<Renderer>(), new List<Renderer>() };
			foreach (var p in parts)
			{
				var node = new GameObject(p.Name).transform;
				node.SetParent(nodes[p.Parent], false);
				node.localPosition = p.Position;
				nodes[p.Name] = node;

				for (int l = 0; l < (withLods ? 2 : 1); l++)
				{
					var go = new GameObject(p.Lod[l].name);
					go.transform.SetParent(node, false);
					go.AddComponent<MeshFilter>().sharedMesh = p.Lod[l];
					var rend = go.AddComponent<MeshRenderer>();
					rend.sharedMaterial = material;
					rend.shadowCastingMode = shadows;
					lod[l].Add(rend);
				}
			}

			// Schlauch: Netz kommt aus der Seilsimulation (CouplerVisual)
			var hose = new GameObject(CouplerVisual.HoseName);
			hose.transform.SetParent(root.transform, false);
			hose.AddComponent<MeshFilter>();
			var hoseRenderer = hose.AddComponent<MeshRenderer>();
			hoseRenderer.sharedMaterial = material;
			hoseRenderer.shadowCastingMode = shadows;
			lod[0].Add(hoseRenderer);
			lod[1].Add(hoseRenderer);

			if (withLods)
			{
				var group = root.AddComponent<LODGroup>();
				group.SetLODs(new[] { new LOD(0.18f, lod[0].ToArray()), new LOD(0.012f, lod[1].ToArray()) });
				group.localReferencePoint = new Vector3(0f, 0f, 0.3f);
				group.size = 1.7f;
			}
			return root;
		}
	}
}
