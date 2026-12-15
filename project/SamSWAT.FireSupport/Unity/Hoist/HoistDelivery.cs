using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>One local pickup. The live winch supplies the cable, the clip supplies its moving end.</summary>
internal sealed class HoistDelivery : IDisposable
{
	private static HoistDeliveryClip s_data;
	private static bool s_tried;
	private readonly GameObject _root = new("TSC delivered harness");
	private readonly AudioSource _cloth;
	private float _heardThrough;
	private readonly HoistDeliveryClip _data;
	private readonly Part[] _parts;
	private readonly HoistVisual _visual;
	private Quaternion _facing;
	private Vector3 _feet;
	private Vector3 _carry;
	private float _frame;
	private float _yaw;
	private HoistDeliveryClip.Sample _sample;

	internal float Weight { get; private set; }
	internal float Transfer { get; private set; }
	internal bool Committed => _frame >= HoistDeliveryClip.Click;
	internal bool Finished => _frame >= HoistDeliveryClip.End;
	internal void GetCamera(out Vector3 eye, out Quaternion look)
	{
		_sample.WinchCamera(out var local, out var view);
		eye = _feet + _carry + _facing * U(local);
		look = _facing * U(view);
	}
	internal bool Playing { get; private set; }
	internal float SampleSeconds => Mathf.Clamp((_frame - HoistDeliveryClip.Start) / 60f, 0f, HoistDeliveryClip.Seconds);
	internal float FacingYaw => _facing.eulerAngles.y;
	internal void MatchRider(float yaw) => _facing = Quaternion.Euler(0f, yaw, 0f);

	private static bool Enabled => (PluginSettings.HoistDelivery?.Value ?? true) &&
		(PluginSettings.HoistVersion2?.Value ?? true) && (PluginSettings.HoistHarnessPose?.Value ?? true);

	internal static void Preload()
	{
		if (Enabled) SharedClip();
	}

	// Both extraction methods read the same immutable animation. The helicopter
	// delivery setting only controls starting the winch sequence.
	internal static HoistDeliveryClip SharedClip()
	{
		if (s_tried) return s_data;
		s_tried = true;
		try
		{
			string path = Path.Combine(FireSupportPlugin.Directory ?? string.Empty, "assets", "content", "hoist", HoistDeliveryClip.FileName);
			using FileStream stream = File.OpenRead(path);
			s_data = new HoistDeliveryClip(stream);
			FireSupportPlugin.LogSource?.LogInfo($"TSC harness delivery ready ({s_data.Parts.Length} parts).");
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC harness delivery unavailable. Using the regular clip-on. {ex.Message}");
		}
		return s_data;
	}

	internal static HoistDelivery Create(HoistVisual visual)
	{
		if (!Enabled) return null;
		Preload();
		if (s_data == null) return null;
		try
		{
			return new HoistDelivery(visual, s_data);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC harness delivery could not start. Using the regular clip-on. {ex.Message}");
			return null;
		}
	}

	private HoistDelivery(HoistVisual visual, HoistDeliveryClip data)
	{
		_visual = visual;
		_data = data;
		_parts = new Part[data.Parts.Length];
		try
		{
			_root.SetActive(false);
			for (int i = 0; i < _parts.Length; i++)
			{
				// The four original closed bands remain in the file for Fulton.
				// Showing them here would put a second loop behind each open sling.
				if (!data.Parts[i].OriginalLoop) _parts[i] = new Part(_root.transform, data.Parts[i]);
			}

			HarnessFoley.Prepare();
			_cloth = HoistSounds.CreateSource(_root, .63f, 1.5f, 12f);

			_visual.ShowHook(false);
			_sample = data.At(HoistDeliveryClip.Catch);
			Draw(_sample, Vector3.zero, Quaternion.identity);
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	// Move the whole packed kit with the existing hook. No animation time elapses while waiting.
	internal void Hang(Vector3 cableEnd, float yaw)
	{
		_yaw = yaw;
		Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
		if (!_root.activeSelf || Playing)
		{
			if (Playing)
			{
				foreach (Part part in _parts) part?.Unbind();
			}

			_sample = _data.At(HoistDeliveryClip.Catch);
			Draw(_sample, Vector3.zero, Quaternion.identity);
			_root.SetActive(true);
			Playing = false;
		}

		_root.transform.SetPositionAndRotation(cableEnd - turn * U(_sample.HookTop), turn);
	}

	internal void Begin(Vector3 feet, Vector3 forward)
	{
		_root.SetActive(true);
		_feet = feet;
		_carry = Vector3.zero;
		_facing = Quaternion.LookRotation(forward, Vector3.up);
		_heardThrough = _frame = HoistDeliveryClip.Start;
		Playing = true;
		Transfer = Weight = 0f;
		FireSupportPlugin.LogSource?.LogInfo("TSC harness delivery started. Both hands take the kit.");
	}

	internal void Bind(HoistHarnessProp harness)
	{
		int pivot = Array.FindIndex(_data.Parts, p => p.Name == "Harness â€¢ Link");
		if (pivot < 0 || harness == null) return;
		var closed = _data.Keys[HoistDeliveryClip.End].Parts;
		for (int i = 0; i < _parts.Length; i++)
		{
			_parts[i]?.Bind(harness, closed[pivot], closed[i]);
		}
	}

	// Called after Write, when each thigh and the pelvis are in their final pose for this frame.
	internal void Fit(HoistHarnessProp harness, Vector3 hookTop, Vector3 up, float yaw)
	{
		// Keep the belt and riser under the hands until both buckles are checked.
		if (_frame <= HoistDeliveryClip.Check) return;
		harness.Update();
		float seat = HoistDeliveryClip.Blend(_frame, HoistDeliveryClip.Check, HoistDeliveryClip.FittingEnd);
		Quaternion hook = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f);
		foreach (Part part in _parts) part?.Fit(seat, Transfer, hookTop, hook);
	}

	internal void Finish(HoistHarnessProp harness)
	{
		foreach (Part part in _parts) part?.KeepClasp(harness);
	}

	internal Vector3 Advance(float time, Vector3 hanging, Vector3 ride, bool playCues = true)
	{
		float last = _heardThrough;
		_frame = HoistDeliveryClip.FrameAt(time);
		// A late observer may skip to mid-fit. Ignore old cues, including after a clock correction.
		_heardThrough = Mathf.Max(last, _frame);
		_sample = _data.At(_frame);
		Transfer = HoistDeliveryClip.Blend(_frame, HoistDeliveryClip.Transfer, HoistDeliveryClip.End);
		Weight = HoistDeliveryClip.Blend(_frame, HoistDeliveryClip.Start, 65f) * (1f - Transfer);

		// Approach from the hook's real position, even if the player triggered from the edge of the zone.
		float approach = HoistDeliveryClip.Blend(_frame, HoistDeliveryClip.Start, HoistDeliveryClip.Catch);
		Quaternion facing = Quaternion.Slerp(Quaternion.Euler(0f, _yaw, 0f), _facing, approach);
		Vector3 local = facing * U(_sample.HookTop);
		Vector3 top = Vector3.Lerp(Vector3.Lerp(hanging, _feet + local, approach), ride, Transfer);
		// Move the authored half of the blend with the cable too. Otherwise the grip lags
		// behind by up to a quarter of the travel while the ride solver takes over.
		_carry = Transfer > 0f ? top - (_feet + local) : Vector3.zero;
		Draw(_sample, top - local, facing);

		Cue(76, HarnessTake.Catch);
		Cue(109, HarnessTake.Release);
		Cue(153, HarnessTake.Unfold);
		Cue(198, HarnessTake.Shoulder);
		Cue(247, HarnessTake.ChestSnap);
		Cue(268, HarnessTake.Draw);
		Cue(HoistDeliveryClip.WaistClick, HarnessTake.Waist);
		Cue(370, HarnessTake.LegLeft);
		Cue(HoistDeliveryClip.LeftClick, HarnessTake.LeftSnap);
		Cue(452, HarnessTake.LegRight);
		Cue(HoistDeliveryClip.RightClick, HarnessTake.RightSnap);
		Cue(HoistDeliveryClip.LeftPull - 10, HarnessTake.PullLeft);
		Cue(HoistDeliveryClip.RightPull - 10, HarnessTake.PullRight);
		Cue(HoistDeliveryClip.Check, HarnessTake.Pat);
		Cue(320 + HoistDeliveryClip.FittingFrames, HarnessTake.Gate);
		return top;

		void Cue(int at, HarnessTake sound)
		{
			if (playCues && last < at && _frame >= at)
			{
				HarnessFoley.Play(_cloth, sound);
			}
		}
	}

	internal void Pose(FultonBodyOutput output)
	{
		Vector3 origin = _feet + _carry;
		_sample.Pose(output, new NVector3(origin.x, origin.y, origin.z),
			new NQuaternion(_facing.x, _facing.y, _facing.z, _facing.w), Weight, keepGrip: Transfer > 0f);
	}

	private void Draw(HoistDeliveryClip.Sample sample, Vector3 origin, Quaternion rotation)
	{
		_root.transform.SetPositionAndRotation(origin, rotation);
		for (int i = 0; i < _parts.Length; i++)
		{
			_parts[i]?.Show(sample, i);
		}
	}

	public void Dispose()
	{
		if (_visual != null) _visual.ShowHook(true);
		if (_root != null)
		{
			_root.SetActive(false);
			Object.Destroy(_root);
		}

		foreach (Part part in _parts) part?.Dispose();
	}

	private static Vector3 U(NVector3 v) => new(v.X, v.Y, v.Z);
	private static Quaternion U(NQuaternion q) => new(q.X, q.Y, q.Z, q.W);

	// Fulton shares the delivery meshes and the transfer to the fitted chest and seat.
	internal sealed class Part : IDisposable
	{
		private readonly Transform _transform;
		private readonly Mesh _mesh;
		private readonly HoistDeliveryClip.Geometry _source;
		private readonly Vector3[] _work;
		private readonly float[] _weights;
		private readonly bool _lower, _riser, _clasp, _hook;
		private Transform _target;
		private Vector3[] _fitted, _blend;
		private float[] _along;
		private Vector3 _closedPosition, _closedScale;
		private Quaternion _closedRotation;
		private bool _worn, _adopted, _blending;

		internal Part(Transform parent, HoistDeliveryClip.Geometry g)
		{
			_source = g;
			_lower = g.Name.StartsWith("Seat â€¢ ", StringComparison.Ordinal);
			_riser = g.Name == "Seat â€¢ SpanRiser";
			_hook = g.Name == "Hook â€¢ Body";
			_clasp = g.Name.StartsWith("Buckle ", StringComparison.Ordinal) ||
				g.Name.StartsWith("Release plate", StringComparison.Ordinal) ||
				g.Name.StartsWith("Chest adjustment tape", StringComparison.Ordinal);
			_weights = new float[g.Delta.Length];
			_work = Array.ConvertAll(g.Points, U);
			Material material = g.Material == "solid"
				? HoistVisual.GetMaterial(new Color(g.Color.X, g.Color.Y, g.Color.Z).gamma, .15f, .4f)
				: HoistPropLibrary.DeliveryMaterial(g.Material);
			var go = new GameObject(g.Name);
			_transform = go.transform;
			_transform.SetParent(parent, false);
			_mesh = new Mesh { name = "TSC delivered " + g.Name };
			try
			{
				if (_weights.Length != 0 || g.Fitted.Length != 0) _mesh.MarkDynamic();
				_mesh.vertices = _work;
				_mesh.normals = Array.ConvertAll(g.Normals, U);
				_mesh.uv = Array.ConvertAll(g.UV, p => new Vector2(p.X, p.Y));
				_mesh.triangles = g.Indices;
				_mesh.RecalculateTangents();
				go.AddComponent<MeshFilter>().sharedMesh = _mesh;
				go.AddComponent<MeshRenderer>().sharedMaterial = material;
			}
			catch
			{
				Dispose();
				throw;
			}
		}

		internal void Bind(HoistHarnessProp harness, HoistDeliveryClip.TransformKey pivot, HoistDeliveryClip.TransformKey closed)
		{
			if (_clasp)
			{
				// The authored pivot sits 228 mm above Spine3. Keep the clasp rigid as
				// the armour fit carries the chest hardware forward.
				_target = harness.Chest;
				var inverse = Quaternion.Inverse(U(pivot.Rotation));
				_closedPosition = Vector3.up * .228f + U(harness.LinkShift) + inverse * U(closed.Position - pivot.Position);
				_closedRotation = inverse * U(closed.Rotation);
				_closedScale = U(closed.Scale);
				return;
			}

			if (_source.Fitted.Length == 0) return;
			MeshFilter filter = harness.FittedPart(_source.Name);
			if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
			Mesh mesh = filter.sharedMesh;
			int count = mesh.vertexCount;
			foreach (int index in _source.Fitted)
			{
				if (index >= count) return;
			}

			_target = filter.transform;
			_fitted = mesh.vertices;
			_blend ??= new Vector3[_work.Length];
			if (_riser)
			{
				// Its lower end follows the belt, while its upper end is still in the hands.
				_along ??= new float[_work.Length];
				float length = Mathf.Max(.01f, mesh.bounds.max.z);
				for (int i = 0; i < _along.Length; i++) _along[i] = Mathf.Clamp01(_fitted[_source.Fitted[i]].z / length);
			}
		}

		internal void Unbind()
		{
			// A cancelled delivery can be picked up again by the same player in this raid.
			if (_worn && _target != null) _target.gameObject.SetActive(false);
			_worn = false;
			_blending = false;
			_target = null;
			_fitted = null;
			if (_blend != null) Upload(_work);
		}

		internal void Fit(float seat, float transfer, Vector3 hookTop, Quaternion hook)
		{
			if (_hook && transfer > 0f)
			{
				Quaternion turn = Quaternion.Slerp(_transform.rotation, hook, transfer);
				_transform.SetPositionAndRotation(hookTop - turn * Vector3.up * HoistBodyPose.RingBelowHookTop, turn);
				return;
			}

			if (_worn || _target == null) return;
			if (_clasp)
			{
				if (transfer > 0f)
				{
					_transform.SetPositionAndRotation(
						Vector3.Lerp(_transform.position, _target.TransformPoint(_closedPosition), transfer),
						Quaternion.Slerp(_transform.rotation, _target.rotation * _closedRotation, transfer));
				}
				return;
			}

			float weight = _lower ? seat : transfer;
			if (weight <= 0f) return;
			if (weight >= 1f && !_riser)
			{
				// Once fitted, use the mesh already attached to the bone for the rest of the ride.
				_worn = true;
				_transform.gameObject.SetActive(false);
				_target.gameObject.SetActive(true);
				return;
			}

			_blending = true;
			Matrix4x4 intoClip = _transform.worldToLocalMatrix * _target.localToWorldMatrix;
			for (int i = 0; i < _work.Length; i++)
			{
				float mix = _riser ? Mathf.Lerp(seat, transfer, _along[i]) : weight;
				var point = intoClip.MultiplyPoint3x4(_fitted[_source.Fitted[i]]);
				_blend[i] = Vector3.Lerp(_work[i], point, mix);
			}
			Upload(_blend);
		}

		internal void KeepClasp(HoistHarnessProp harness)
		{
			if (!_clasp || _target == null || _adopted) return;
			harness.KeepClasp(_transform, _mesh);
			_adopted = true;
			_transform.localPosition = _closedPosition;
			_transform.localRotation = _closedRotation;
			_transform.localScale = _closedScale;
			_transform.gameObject.SetActive(true);
		}

		internal void Show(HoistDeliveryClip.Sample sample, int index)
		{
			if (_worn || _adopted) return;
			var a = sample.A.Parts[index];
			var b = sample.B.Parts[index];
			if (_transform.gameObject.activeSelf != a.Visible) _transform.gameObject.SetActive(a.Visible);
			if (!a.Visible) return;
			_transform.localPosition = Vector3.Lerp(U(a.Position), U(b.Position), sample.T);
			_transform.localRotation = Quaternion.Slerp(U(a.Rotation), U(b.Rotation), sample.T);
			_transform.localScale = Vector3.Lerp(U(a.Scale), U(b.Scale), sample.T);
			bool changed = false;
			for (int j = 0; j < _weights.Length; j++)
			{
				float v = sample.Weight(_source.Offset + j);
				changed |= _weights[j] != v;
				_weights[j] = v;
			}

			if (!changed) return;
			var sources = _source.MotionSource;
			for (int i = 0; i < _work.Length; i++)
			{
				int source = sources.Length == 0 ? i : sources[i];
				_work[i] = source == i ? U(_source.Deform(i, _weights)) : _work[source];
			}

			// During fitting the post-pose pass uploads the combined shape once.
			if (!_blending) Upload(_work);
		}

		private void Upload(Vector3[] points)
		{
			_mesh.vertices = points;
			_mesh.RecalculateBounds();
			_mesh.RecalculateNormals();
			_mesh.RecalculateTangents();
		}

		public void Dispose()
		{
			if (!_adopted && _mesh != null) Object.Destroy(_mesh);
		}
	}
}
