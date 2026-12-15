using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// A local visual owned by one recon flight. Its mesh and material data come
// from extras/recon-airframe/build_recon.py, also used for the Forge render.
internal sealed class ReconAircraftVisual : MonoBehaviour
{
	private readonly List<UnityEngine.Object> _owned = new();
	private Transform _propeller;

	internal void Build(bool withAudio)
	{
		using Stream stream = FireSupportPlugin.Content.Recon.Open("recon.bin");
		using var reader = new BinaryReader(stream);
		if (reader.ReadUInt32() != 0x31435352) // RSC1
		{
			throw new InvalidDataException("Unknown recon aircraft mesh version.");
		}

		int count = reader.ReadInt32();
		Vector3 pivot = ReadVector(reader);
		Shader shader = FindSurfaceShader();
		var paint = new Material[count];
		for (int i = 0; i < count; ++i)
		{
			Vector3 rgb = ReadVector(reader);
			float roughness = reader.ReadSingle();
			float metallic = reader.ReadSingle();
			Material material = Own(new Material(shader));
			material.color = new Color(rgb.x, rgb.y, rgb.z).gamma;
			if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 1f - roughness);
			if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
			paint[i] = material;
		}

		ReadPart(reader, gameObject, paint);
		_propeller = new GameObject("Recon propeller").transform;
		_propeller.SetParent(transform, false);
		_propeller.localPosition = pivot;
		ReadPart(reader, _propeller.gameObject, paint);
		if (withAudio)
		{
			AddMotorLoop();
		}
	}

	internal void Spin(float elapsed)
	{
		_propeller.localRotation = Quaternion.AngleAxis(elapsed * 4272f, Vector3.forward);
	}

	private static Shader FindSurfaceShader()
	{
		foreach (string name in new[] { "Standard", "Legacy Shaders/Diffuse", "Unlit/Color" })
		{
			Shader shader = Shader.Find(name);
			if (shader != null && shader.isSupported) return shader;
		}

		throw new InvalidOperationException("Recon aircraft requires a supported surface shader.");
	}

	private static Vector3 ReadVector(BinaryReader reader) =>
		new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

	private void ReadPart(BinaryReader reader, GameObject part, Material[] paint)
	{
		int count = reader.ReadInt32();
		var vertices = new Vector3[count];
		var normals = new Vector3[count];
		for (int i = 0; i < count; ++i)
		{
			vertices[i] = ReadVector(reader);
			normals[i] = ReadVector(reader);
		}

		Mesh mesh = Own(new Mesh { name = part.name, vertices = vertices, normals = normals });
		var used = new List<Material>();
		foreach (Material material in paint)
		{
			int length = reader.ReadInt32();
			if (length == 0) continue;
			var indices = new int[length];
			for (int i = 0; i < length; ++i) indices[i] = reader.ReadUInt16();
			used.Add(material);
			mesh.subMeshCount = used.Count;
			mesh.SetTriangles(indices, used.Count - 1, false);
		}

		mesh.RecalculateBounds();
		mesh.UploadMeshData(true);
		part.AddComponent<MeshFilter>().sharedMesh = mesh;
		part.AddComponent<MeshRenderer>().sharedMaterials = used.ToArray();
	}

	private void AddMotorLoop()
	{
		// Integer harmonics close exactly at the loop boundary. No jet audio
		// or additional asset bundle is needed for a recon-only request.
		const int rate = 16000;
		var samples = new float[rate * 2];
		for (int i = 0; i < samples.Length; ++i)
		{
			double t = 2 * Math.PI * i / rate;
			double phase = 71 * t + 0.6 * Math.Sin(2.5 * t) + 0.32 * Math.Sin(5 * t);
			double tone = .36 * Math.Sin(phase) + .18 * Math.Sin(2 * phase) + .09 * Math.Sin(4 * phase);
			samples[i] = (float)(tone * (.82 + .11 * Math.Sin(3 * t) + .07 * Math.Cos(13 * t)));
		}

		AudioClip clip = Own(AudioClip.Create("TSC recon motor", samples.Length, 1, rate, false));
		clip.SetData(samples, 0);
		AudioSource source = gameObject.AddComponent<AudioSource>();
		source.playOnAwake = false;
		source.clip = clip;
		source.loop = true;
	}

	private T Own<T>(T resource) where T : UnityEngine.Object
	{
		_owned.Add(resource);
		return resource;
	}

	private void OnDestroy()
	{
		foreach (UnityEngine.Object resource in _owned)
		{
			if (resource != null) Destroy(resource);
		}
	}
}
