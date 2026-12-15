using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Per-raid, shared render data for the pool's visual aircraft only. The prefab
// stays untouched so unrelated services using the bundle retain their own art.
internal sealed class JetAppearance : IDisposable
{
	private readonly Mesh[] _meshes = new Mesh[3];
	private readonly Material[][] _slots = new Material[3][];
	private readonly Material[] _materials = new Material[64];
	private readonly Texture2D[] _textures = new Texture2D[64];
	private Material _glass;

	internal static JetAppearance Load()
	{
		if (Application.isBatchMode) return null;
		var art = new JetAppearance();
		try
		{
			var path = Path.Combine(FireSupportPlugin.Directory ?? string.Empty, "assets", "content", "vehicles", "tsc_flight.bytes");
			Require(new FileInfo(path).Length <= 48L * 1024 * 1024);
			using var file = new MemoryStream(File.ReadAllBytes(path), false);
			using var input = new BinaryReader(file);
			Require(new string(input.ReadChars(8)) == "TSCJET01");
			art.ReadMaterials(input);
			for (int i = 0; i < art._meshes.Length; ++i) art.ReadMesh(input, i);
			Require(file.Position == file.Length);
			FireSupportPlugin.LogSource?.LogInfo("TSC flight model loaded with cockpit and distance mesh.");
			return art;
		}
		catch (Exception ex)
		{
			art.Dispose();
			FireSupportPlugin.LogSource?.LogWarning($"TSC using original aircraft artwork: {ex.Message}");
			return null;
		}
	}

	private static void Require(bool valid)
	{
		if (!valid) throw new InvalidDataException("Invalid TSC flight mesh or texture");
	}

	private void ReadMaterials(BinaryReader input)
	{
		int count = input.ReadInt32();
		Require(count > 0 && count <= _materials.Length);
		var shader = Shader.Find("Standard");
		if (shader == null || !shader.isSupported) throw new InvalidOperationException("Standard shader unavailable");
		for (int i = 0; i < count; ++i)
		{
			int bytes = input.ReadInt32();
			Require(bytes >= 0 && bytes <= 4 * 1024 * 1024);
			var material = _materials[i] = new Material(shader) { name = "TSC • Aircraft " + i };
			material.SetFloat("_Metallic", .05f);
			material.SetFloat("_Glossiness", .5f);
			if (bytes == 0)
			{
				material.color = new Color(.42f, .45f, .47f);
				continue;
			}
			byte[] png = input.ReadBytes(bytes);
			Require(png.Length == bytes && bytes >= 24 && png[0] == 137 && png[1] == 80);
			int Dimension(int offset) => (png[offset] << 24) | (png[offset+1] << 16) | (png[offset+2] << 8) | png[offset+3];
			Require(Dimension(16) is > 0 and <= 1024 && Dimension(20) is > 0 and <= 1024);
			var texture = _textures[i] = new Texture2D(2, 2, TextureFormat.RGBA32, true)
				{ name = "TSC • Flight " + i, filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Repeat };
			Require(texture.LoadImage(png, false));
			texture.Compress(false);
			texture.Apply(false, true);
			material.mainTexture = texture;
			// A faint fill keeps the instrument faces legible under the glare shield.
			material.SetTexture("_EmissionMap", texture);
			material.SetColor("_EmissionColor", Color.white * .025f);
			material.EnableKeyword("_EMISSION");
		}

		_glass = new Material(shader) { name = "TSC • Canopy", color = new Color(.13f,.21f,.25f,.32f) };
		_glass.SetFloat("_Mode", 3f);
		_glass.SetOverrideTag("RenderType", "Transparent");
		_glass.SetInt("_SrcBlend", (int)BlendMode.One);
		_glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
		_glass.SetInt("_ZWrite", 0);
		_glass.SetFloat("_Glossiness", .85f);
		_glass.SetFloat("_Metallic", .36f);
		_glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
		_glass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
	}

	private void ReadMesh(BinaryReader input, int level)
	{
		int n = input.ReadInt32();
		Require(n > 0 && n <= 250000);
		var vertices = new Vector3[n];
		var normals = new Vector3[n];
		var uv = new Vector2[n];
		for (int i = 0; i < n; ++i)
		{
			vertices[i] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
			Require(vertices[i].sqrMagnitude < 225);
		}
		for (int i = 0; i < n; ++i)
			normals[i] = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16()) / 32767f;
		for (int i = 0; i < n; ++i)
		{
			uv[i] = new Vector2(input.ReadSingle(), input.ReadSingle());
			Require(uv[i].sqrMagnitude < 65536f);
		}
		int submeshes = input.ReadInt32();
		Require(submeshes > 0 && submeshes <= 64);
		var mesh = _meshes[level] = new Mesh
		{
			name = "TSC • Thunderbolt " + level,
			indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
			vertices = vertices, normals = normals, uv = uv, subMeshCount = submeshes
		};
		var slots = _slots[level] = new Material[submeshes];
		int total = 0;
		for (int sub = 0; sub < submeshes; ++sub)
		{
			int index = input.ReadInt32(), length = input.ReadInt32();
			Require(level == 2 ? index == -1 : index >= 0 && index < _materials.Length && _materials[index] != null);
			Require(length > 0 && length % 3 == 0 && length <= 750000 - total);
			total += length;
			slots[sub] = index == -1 ? _glass : _materials[index];
			var indices = new int[length];
			for (int i = 0; i < length; ++i)
			{
				indices[i] = input.ReadInt32();
				Require((uint)indices[i] < n);
			}
			mesh.SetTriangles(indices, sub, false);
		}
		mesh.RecalculateBounds();
		mesh.UploadMeshData(true);
	}

	internal void Attach(Transform aircraft)
	{
		GameObject root = null;
		try
		{
			MeshRenderer original = null;
			foreach (var part in aircraft.GetComponentsInChildren<MeshRenderer>(true))
				if (part.name == "SKM_VHC_A10Warthog_LOD0") { original = part; break; }
			if (original == null) return;
			root = new GameObject("TSC Flight Model");
			root.transform.SetParent(aircraft, false);
			Renderer Part(string name, int level)
			{
				var go = new GameObject(name) { layer = original.gameObject.layer };
				go.transform.SetParent(root.transform, false);
				go.AddComponent<MeshFilter>().sharedMesh = _meshes[level];
				var part = go.AddComponent<MeshRenderer>();
				part.sharedMaterials = _slots[level];
				part.allowOcclusionWhenDynamic = false;
				if (level == 2) part.shadowCastingMode = ShadowCastingMode.Off;
				return part;
			}
			var near = Part("Airframe", 0);
			var far = Part("Distance", 1);
			Part("Canopy", 2);
			var lod = root.AddComponent<LODGroup>();
			lod.SetLODs(new[] { new LOD(.065f, new[] { near }), new LOD(0f, new[] { far }) });
			lod.RecalculateBounds();
			original.enabled = false;
		}
		catch (Exception ex)
		{
			if (root != null)
			{
				root.SetActive(false);
				Object.Destroy(root);
			}
			FireSupportPlugin.LogSource?.LogWarning($"TSC retained original jet renderer: {ex.Message}");
		}
	}

	public void Dispose()
	{
		foreach (var mesh in _meshes) if (mesh != null) Object.Destroy(mesh);
		foreach (var mat in _materials) if (mat != null) Object.Destroy(mat);
		foreach (var texture in _textures) if (texture != null) Object.Destroy(texture);
		if (_glass != null) Object.Destroy(_glass);
	}
}
