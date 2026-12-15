using System;
using EFT.Interactive;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Mount the level's green suitcase on the TSC carrier if available.
/// Keep the finish on its matching UVs. No
/// container component, item IDs, inventory, map colliders or scripts are
/// instantiated. In particular the original crate is still lootable.</summary>
internal sealed class CargoCase
{
	private readonly Mesh _base, _lid;
	private readonly Material _baseFinish, _lidFinish;
	private readonly string _model;
	private const string Olive = "plastic_suitcase_110_open";
	private HoistPropInstance _authored;
	private readonly Transform[] _eyes = new Transform[4];
	private Transform _left, _right;
	internal Transform Spreader { get; private set; }
	internal Transform Webbing => _authored?.Part("Webbing");
	internal float Width { get; private set; }
	internal float Depth { get; private set; }
	internal float Height { get; private set; }

	private CargoCase() { }

	internal GameObject Create()
	{
		var prop = HoistPropLibrary.Instantiate("Cargo", "TSC • Cargo pickup");
		if (prop == null || prop.Part("Body") == null || prop.Part("Lid") == null || prop.Part("Spreader") == null)
		{
			if (prop != null) UnityEngine.Object.Destroy(prop.Root);
			return Valid ? new GameObject("TSC • Cargo pickup") : null;
		}
		_authored = prop;
		Width = CargoCradle.Width;
		Depth = CargoCradle.Depth;
		Height = .85f;
		_left = prop.Part("CatchLeft");
		_right = prop.Part("CatchRight");
		Spreader = prop.Part("Spreader");
		for (int i = 0; i < 4; ++i) _eyes[i] = prop.Anchor("Eye" + i);
		return prop.Root;
	}

	internal Vector3 Eye(Transform root, int i) => _eyes[i] != null ? _eyes[i].position
		: root.TransformPoint(new Vector3((i % 2 == 0 ? -.49f : .49f) * Width, Height * .55f, (i < 2 ? -.35f : .35f) * Depth));

	internal void ReleaseCatches(float open)
	{
		if (_left != null) _left.localRotation = Quaternion.Euler(CargoMotion.Latch(open, true), 0, 0);
		if (_right != null) _right.localRotation = Quaternion.Euler(CargoMotion.Latch(open, false), 0, 0);
	}

	private CargoCase(string model, Mesh bottom, Mesh lid, Material finish, Material lidFinish)
	{
		_model = model;
		_base = bottom;
		_lid = lid;
		_baseFinish = finish;
		_lidFinish = lidFinish;
		// The game meshes are authored Z-up. Use the actual bounds rather than
		// assuming that every suitcase has the same hinge pivot.
		Width = bottom.bounds.size.x;
		Depth = bottom.bounds.size.y;
		Height = bottom.bounds.size.z + lid.bounds.size.z;
	}

	private static bool Same(string name, string expected) =>
		string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);

	// Resolve references once before fly-in. Nothing is kept across requests.
	internal static CargoCase Prepare()
	{
		try { return FindShell() ?? new CargoCase(); }
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC cargo will use its own case. Level lookup failed: {ex.Message}");
			return new CargoCase();
		}
	}

	private static CargoCase FindShell()
	{
		CargoCase alternate = null;
		int best = int.MaxValue;
		foreach (var source in Resources.FindObjectsOfTypeAll<LootableContainer>())
		{
			if (source == null || source.transform.parent == null) continue;
			var parent = source.transform.parent;
			string model = parent.name;
			int suffix = model.IndexOf('(');
			if (suffix > 0) model = model.Substring(0, suffix).TrimEnd();
			int rank = Same(model, Olive) ? 0
				: Same(model, "plastic_suitcase_140_open") ? 1
				: Same(model, "plastic_suitcase_64_open") ? 2
				: Same(model, "plastic_suitcase_110x45_open") ? 3 : int.MaxValue;
			if (rank >= best) continue;
			MeshFilter body = null, lid = null;
			foreach (var part in parent.GetComponentsInChildren<MeshFilter>(true))
			{
				if (part.sharedMesh == null) continue;
				if (Same(part.sharedMesh.name, model + "_LOD0")) body = part;
				if (Same(part.sharedMesh.name, model + "_cover_LOD0")) lid = part;
			}
			if (body == null || lid == null || body.sharedMesh == null || lid.sharedMesh == null) continue;
			var a = body.GetComponent<MeshRenderer>();
			var b = lid.GetComponent<MeshRenderer>();
			if (a == null || b == null || a.sharedMaterial == null || b.sharedMaterial == null) continue;
			var candidate = new CargoCase(model, body.sharedMesh, lid.sharedMesh, a.sharedMaterial, b.sharedMaterial);
			if (!candidate.Valid) continue;
			if (rank == 0 && candidate.FitsCarrier) return candidate;
			alternate = candidate;
			best = rank;
		}

		// Some maps stream the olive case without placing an active loot point.
		Material oliveFinish = null;
		foreach (var finish in Resources.FindObjectsOfTypeAll<Material>())
		{
			if (finish != null && Same(finish.name, "plastic_suitcase_110_DIF") && HasMaps(finish))
			{
				oliveFinish = finish;
				break;
			}
		}
		if (oliveFinish == null) return alternate;
		Mesh bottom = null, cover = null;
		foreach (var mesh in Resources.FindObjectsOfTypeAll<Mesh>())
		{
			if (mesh == null) continue;
			string name = mesh.name;
			if (Same(name, "plastic_suitcase_110_open_LOD0")) bottom = mesh;
			else if (Same(name, "plastic_suitcase_110_open_cover_LOD0")) cover = mesh;
			if (bottom != null && cover != null) break;
		}
		if (bottom != null && cover != null)
		{
			var candidate = new CargoCase(Olive, bottom, cover, oliveFinish, oliveFinish);
			if (candidate.FitsCarrier) return candidate;
		}
		return alternate;
	}

	private bool Valid => _base != null && _lid != null && _baseFinish != null && _lidFinish != null &&
		Width > .35f && Width < 1.7f && Depth > .25f && Depth < 1f &&
		Height > .11f && Height < 1f && _base.subMeshCount == 1 && _lid.subMeshCount == 1;

	private static bool HasMaps(Material material)
	{
		bool Has(string key) => material.HasProperty(key) && material.GetTexture(key) != null;
		return material.shader != null && material.shader.isSupported && Has("_MainTex") && Has("_BumpMap") && Has("_SpecMap");
	}

	private bool FitsCarrier
	{
		get
		{
			static System.Numerics.Vector3 Size(Mesh mesh)
			{
				var s = mesh.bounds.size;
				return new System.Numerics.Vector3(s.x, s.y, s.z);
			}
			return Same(_model, Olive) && Valid && CargoCradle.Fits(Size(_base), Size(_lid))
				&& HasMaps(_baseFinish) && HasMaps(_lidFinish);
		}
	}

	internal Transform Mount(Transform root)
	{
		Transform Part(string name, Transform parent, Mesh mesh, Material material, Vector3 offset)
		{
			var part = new GameObject(name);
			part.transform.SetParent(parent, false);
			var upright = Quaternion.Euler(-90f, 0, 0);
			var bounds = mesh.bounds;
			part.transform.localRotation = upright;
			part.transform.localPosition = offset - upright * new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
			part.AddComponent<MeshFilter>().sharedMesh = mesh;
			part.AddComponent<MeshRenderer>().sharedMaterial = material;
			return part.transform;
		}

		if (_authored != null)
		{
			var lid = _authored.Part("Lid");
			var cap = _authored.Part("Cap");
			// Both pivots are at the same hinge. Keep the rails on the moving leaf.
			if (cap != null) cap.SetParent(lid, true);
			if (cap != null && _authored.Part("Carrier") != null && FitsCarrier)
			{
				Part("Level body", root, _base, _baseFinish, Vector3.up * CargoCradle.Deck);
				Part("Level cover", lid, _lid, _lidFinish, Vector3.back * CargoCradle.HingeDepth);
				_authored.Part("Body").GetComponent<MeshRenderer>().enabled = false;
				lid.GetComponent<MeshRenderer>().enabled = false;
				FireSupportPlugin.LogSource?.LogInfo($"TSC cargo mounted {_model} with {_baseFinish.name} on the carrier.");
			}
			else FireSupportPlugin.LogSource?.LogInfo("TSC cargo mounted the TSC shell on the carrier.");
			return lid;
		}
		Part("Cargo", root, _base, _baseFinish, Vector3.zero);
		var hinge = new GameObject("Cargo hinge").transform;
		hinge.SetParent(root, false);
		hinge.localPosition = new Vector3(0f, _base.bounds.size.z, Depth * .5f);
		Part("Cover", hinge, _lid, _lidFinish, Vector3.back * (Depth * .5f));
		FireSupportPlugin.LogSource?.LogInfo($"TSC cargo using the level's {_model}.");
		return hinge;
	}
}
