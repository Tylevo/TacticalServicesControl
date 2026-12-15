using System.Collections.Generic;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Deform the baked one-metre web along each sling. Its width follows the
/// pins, independent of the observer. Only the four private meshes are mutable.</summary>
internal sealed class CargoWebbing
{
	private readonly Mesh[] _strips = new Mesh[4];
	private readonly GameObject[] _slings = new GameObject[4];
	private readonly Vector3[] _rest, _normal, _positions, _normals;
	private readonly Vector4[] _tangent, _tangents;
	private readonly int[] _row;
	private readonly float[] _distances;
	private readonly Quaternion[] _frames;
	private readonly Vector3[] _centres;
	private float _lastSlack = -1f, _lastHeight, _lastGather;

	internal CargoWebbing(Transform template)
	{
		var mesh = template.GetComponent<MeshFilter>().sharedMesh;
		_rest = mesh.vertices;
		_normal = mesh.normals;
		_tangent = mesh.tangents;
		_positions = new Vector3[_rest.Length];
		_normals = new Vector3[_rest.Length];
		_tangents = new Vector4[_tangent.Length];
		// Seams, reinforcement and both faces share the same transport
		// frame at any given distance along the strap.
		var distances = new Dictionary<float, int>();
		_row = new int[_rest.Length];
		for (int i = 0; i < _rest.Length; ++i)
		{
			float t = _rest[i].y;
			if (!distances.TryGetValue(t, out int row))
			{
				row = distances.Count;
				distances.Add(t, row);
			}
			_row[i] = row;
			_rest[i].y = 0f;
		}
		_distances = new float[distances.Count];
		foreach (var entry in distances) _distances[entry.Value] = entry.Key;
		_frames = new Quaternion[distances.Count];
		_centres = new Vector3[distances.Count];
		try
		{
			for (int i = 0; i < _strips.Length; ++i)
			{
				Transform strip = i == 0 ? template : Object.Instantiate(template, template.parent, false);
				strip.name = "Cargo sling " + i;
				_slings[i] = strip.gameObject;
				_strips[i] = Object.Instantiate(mesh);
				_strips[i].MarkDynamic();
				strip.GetComponent<MeshFilter>().sharedMesh = _strips[i];
			}
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	// The beam and the lower pins move in case space. Between take-up and
	// touchdown the entire assembly moves as one, with no per-frame mesh upload.
	internal void Pose(float slack, CargoCase cargo, float gather = 0f)
	{
		// The same four strips pay out on arrival and wind back in on
		// pickup. Clearing a mesh would also discard its indices and UVs.
		// Hide the last fraction of a millimetre before the two pins
		// coincide and the strip direction becomes undefined.
		const float packed = .999f;
		bool stowed = gather >= packed;
		if (stowed != (_lastGather >= packed))
			foreach (var sling in _slings) sling.SetActive(!stowed);
		if (stowed)
		{
			_lastGather = gather;
			return;
		}
		Transform beam = cargo.Spreader;
		float height = beam.localPosition.y;
		if (slack == _lastSlack && height == _lastHeight && gather == _lastGather) return;
		_lastSlack = slack;
		_lastHeight = height;
		_lastGather = gather;
		for (int i = 0; i < _strips.Length; i++)
		{
			int side = (i & 1) == 0 ? -1 : 1;
			int front = i < 2 ? -1 : 1;
			var start = beam.parent.InverseTransformPoint(cargo.Eye(beam.parent, i));
			var end = beam.localPosition + new Vector3(.62f * side, -.046f, .023f * front);
			start = Vector3.Lerp(start, end, gather);
			var bend = CargoCradle.Bend(side, front, slack);
			var bow = new Vector3(bend.X, bend.Y, bend.Z);
			var span = end - start;
			for (int k = 0; k < _distances.Length; ++k)
			{
				float t = _distances[k];
				Vector3 axis = span + 4f * (1f - 2f * t) * bow;
				_frames[k] = Quaternion.LookRotation(Vector3.Cross(Vector3.right, axis), axis);
				_centres[k] = start + t * span + 4f * t * (1f - t) * bow;
			}
			for (int j = 0; j < _rest.Length; j++)
			{
				var rotation = _frames[_row[j]];
				_positions[j] = _centres[_row[j]] + rotation * _rest[j];
				_normals[j] = rotation * _normal[j];
				if (j < _tangent.Length)
				{
					Vector4 tangent = _tangent[j];
					Vector3 direction = rotation * new Vector3(tangent.x, tangent.y, tangent.z);
					_tangents[j] = new Vector4(direction.x, direction.y, direction.z, tangent.w);
				}
			}
			Mesh m = _strips[i];
			m.vertices = _positions;
			m.normals = _normals;
			if (_tangents.Length > 0) m.tangents = _tangents;
			m.RecalculateBounds();
		}
	}

	internal void Dispose()
	{
		for (int i = 0; i < _strips.Length; ++i)
		{
			if (_strips[i] != null) Object.Destroy(_strips[i]);
			_strips[i] = null;
		}
	}
}
