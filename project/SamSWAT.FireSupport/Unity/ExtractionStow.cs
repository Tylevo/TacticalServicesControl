using EFT;
using EFT.InventoryLogic;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// SlotView loads asynchronously, often *after* the arm pose has started.
// Only read the equipped id to select the moving slot. Use displayed meshes.
// The copies below contain only rendering components. No live sockets,
// colliders, animator transforms or hands-controller objects are moved.
internal sealed class ExtractionStow : IDisposable
{
	private readonly Slot _first = new(EquipmentSlot.FirstPrimaryWeapon);
	private readonly Slot _second = new(EquipmentSlot.SecondPrimaryWeapon);
	private Display _held;
	private GameObject _source;
	private int _take;
	private float _phase;
	private readonly SlingHands _hands = new();
	internal bool HasSnapshot => _held != null;

	internal static byte HeldSlot(Player player)
	{
		var id = player.HandsController?.Item?.Id;
		var kit = player.Profile?.Inventory?.Equipment;
		if (id == null || kit == null) return 0;
		if (kit.GetSlot(EquipmentSlot.FirstPrimaryWeapon)?.ContainedItem?.Id == id) return 1;
		if (kit.GetSlot(EquipmentSlot.SecondPrimaryWeapon)?.ContainedItem?.Id == id) return 2;
		return 0;
	}

	// Capture before EFT starts its own handoff. On the observer this may
	// arrive after the controller has gone, in which case use the slot mesh.
	internal void Begin(Player player, SlingCue cue)
	{
		if (_take == cue.Id) return;
		ReleaseSnapshot();
		if (_first.Image?.InMotion == true) _first.Clear();
		if (_second.Image?.InMotion == true) _second.Clear();
		_hands.Reset();
		_take = cue.Id;
		_phase = 0;
		if (!cue.Active || cue.Phase >= 1f || HeldSlot(player) != cue.Slot) return;
		var model = player.HandsController?.ControllerGameObject;
		var chest = player.PlayerBones?.Spine3?.Original;
		var body = player.PlayerBody;
		if (body?.SlotViews == null || chest == null || model == null || !model.activeInHierarchy ||
		    chest.IsChildOf(model.transform)) return;
		var candidate = new Display();
		try
		{
			var renderers = model.GetComponentsInChildren<Renderer>(true);
			if (!candidate.Build(model, chest, renderers, cue.Slot == 2,
				View(body, EquipmentSlot.Backpack)?.Model != null, player.IsYourPlayer, true)) return;
			_source = model;
			_held = candidate;
		}
		finally { if (_held != candidate) candidate.Dispose(); }
	}

	private void ReleaseSnapshot()
	{
		_held?.Dispose();
		_held = null;
		_source = null;
	}

	internal void Draw(Player player, Transform chest, SlingCue cue = default, bool firstPerson = false,
		Transform[] arms = null, int first = 0)
	{
		var body = player != null ? player.PlayerBody : null;
		if (chest == null || body?.SlotViews == null)
		{
			Dispose();
			return;
		}
		bool pack = View(body, EquipmentSlot.Backpack)?.Model != null;
		bool local = player.IsYourPlayer;
		Begin(player, cue);
		if (_held != null && (_source == null || _source != player.HandsController?.ControllerGameObject))
			_held.RestoreSources();
		_phase = Mathf.Max(_phase, cue.Phase);
		if (!firstPerson || cue.Slot == 1) _first.Draw(body, chest, pack, local);
		else _first.Clear();
		if (!firstPerson || cue.Slot == 2) _second.Draw(body, chest, pack, local);
		else _second.Clear();
		var selected = cue.Slot == 1 ? _first.Image : cue.Slot == 2 ? _second.Image : null;
		if (_held != null && (!_held.Visible || (_phase >= 1f && (selected != null || cue.Seconds > .95f ||
		    (firstPerson && (_source == null || _source != player.HandsController?.ControllerGameObject))))))
			ReleaseSnapshot();
		bool showSlot = _held == null && (!firstPerson || _phase < 1f);
		_first.Image?.Show(cue.Slot == 1 ? showSlot : !firstPerson, firstPerson);
		_second.Image?.Show(cue.Slot == 2 ? showSlot : !firstPerson, firstPerson);
		var moving = _held ?? selected;
		if (moving != null && (_phase < 1f || moving.InMotion || moving == _held))
		{
			moving.Show(!firstPerson || _phase < 1f, firstPerson);
			moving.Animate(chest, _phase, _hands, arms, first);
		}
	}

	private static PlayerBody.SlotView View(PlayerBody body, EquipmentSlot slot) =>
		body.SlotViews.ContainsKey(slot) ? body.SlotViews.GetByKey(slot) : null;

	public void Dispose()
	{
		ReleaseSnapshot();
		_take = 0;
		_phase = 0;
		_hands.Reset();
		_first.Clear();
		_second.Clear();
	}

	private sealed class Slot
	{
		private readonly EquipmentSlot _slot;
		private GameObject _model;
		private Transform _socket, _chest;
		private Renderer[] _renderers;
		private bool _pack, _warned;
		private Display _display;
		internal Display Image => _display;
		private float _retry;

		internal Slot(EquipmentSlot slot) => _slot = slot;

		internal void Draw(PlayerBody body, Transform chest, bool pack, bool local)
		{
			var view = View(body, _slot);
			var model = view?.Model;
			if (model == null || !model.activeInHierarchy || model.transform.parent == null ||
			    view.Renderers == null || chest.IsChildOf(model.transform))
			{
				Clear();
				return;
			}
			if (model != _model || _socket != model.transform.parent || _chest != chest ||
			    !ReferenceEquals(_renderers, view.Renderers) || _pack != pack)
			{
				Clear();
				_model = model;
				_socket = model.transform.parent;
				_chest = chest;
				_renderers = view.Renderers;
				_pack = pack;
			}
			if (_display != null)
			{
				if (_display.Visible) return;
				_display.Dispose();
				_display = null;
			}
			if (Time.unscaledTime < _retry) return;
			var candidate = new Display();
			try
			{
				if (candidate.Build(model, chest, _renderers, _slot == EquipmentSlot.SecondPrimaryWeapon, pack, local))
				{
					_display = candidate;
					FireSupportPlugin.LogSource?.LogInfo($"TSC stow bound {_slot}, length {candidate.Length:F2}, pack={pack}.");
					return;
				}
				_retry = Time.unscaledTime + .2f;
			}
			catch (Exception e)
			{
				if (!_warned) FireSupportPlugin.LogSource?.LogWarning($"TSC stow skipped {_slot}: {e.Message}");
				_warned = true;
				_retry = Time.unscaledTime + 1f;
			}
			finally
			{
				if (_display != candidate) candidate.Dispose();
			}
		}

		internal void Clear()
		{
			_display?.Dispose();
			_display = null;
			_model = null;
			_socket = _chest = null;
			_renderers = null;
			_retry = 0;
		}
	}

	private sealed class Display : IDisposable
	{
		private GameObject _frame;
		private Transform _group;
		private GameObject _band;
		private Mesh _ribbon;
		private Vector3[] _strip;
		private ExtractionStowFit _fit;
		private V _pivot, _start;
		private System.Numerics.Quaternion _facing;
		internal bool InMotion { get; private set; }
		private readonly List<Renderer> _hidden = new();
		private readonly List<Mesh> _owned = new();
		internal float Length { get; private set; }
		internal bool Visible => _frame != null && _frame.activeInHierarchy;

		internal bool Build(GameObject model, Transform chest, Renderer[] sources, bool second, bool pack, bool local, bool held = false)
		{
			_frame = new GameObject("TSC stowed equipment");
			_frame.SetActive(false);
			var frame = _frame.transform;
			frame.SetParent(chest, false);
			var bind = FultonSkeleton.BindRotation(FultonBone.Spine3);
			frame.localRotation = Quaternion.Inverse(new Quaternion(bind.X, bind.Y, bind.Z, bind.W));

			var group = _group = new GameObject("Display mesh").transform;
			group.SetParent(frame, false);
			var lower = LowerLevels(model);
			var bounds = new Bounds();
			bool any = false;
			int layer = model.layer;
			var space = Quaternion.Inverse(model.transform.rotation);
			foreach (var source in sources)
			{
				// EFT disables every local SlotView renderer on creation, even
				// when an external camera later changes PointOfView. Only this
				// third-person copy can draw those meshes. Leave enabled alone.
				if (source == null || source.forceRenderingOff || ((!local || held) && !source.enabled) || !source.gameObject.activeInHierarchy ||
				    source is not (MeshRenderer or SkinnedMeshRenderer) || !source.transform.IsChildOf(model.transform)) continue;
				if (held && ExternalSkin(source, model)) continue;
				if (lower.Contains(source)) continue;
				Mesh mesh;
				if (source is SkinnedMeshRenderer skin)
				{
					if (skin.sharedMesh == null) continue;
					mesh = new Mesh { name = "TSC stow snapshot" };
					_owned.Add(mesh);
					skin.BakeMesh(mesh, false);
				}
				else mesh = source.GetComponent<MeshFilter>()?.sharedMesh;
				if (mesh == null || mesh.vertexCount == 0) continue;

				// Cache this rigid snapshot once. Preserve the authored scale,
				// including child offsets and modded parts, in a common frame.
				layer = source.gameObject.layer;
				var copy = new GameObject(source.name) { layer = layer };
				var t = copy.transform;
				t.SetParent(group, false);
				t.localPosition = space * (source.transform.position - model.transform.position);
				t.localRotation = space * source.transform.rotation;
				t.localScale = source.transform.lossyScale;
				copy.AddComponent<MeshFilter>().sharedMesh = mesh;
				var draw = copy.AddComponent<MeshRenderer>();
				draw.sharedMaterials = source.sharedMaterials;
				draw.shadowCastingMode = local && source.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
					? UnityEngine.Rendering.ShadowCastingMode.On : source.shadowCastingMode;
				draw.receiveShadows = source.receiveShadows;
				if (source.HasPropertyBlock())
				{
					var block = new MaterialPropertyBlock();
					source.GetPropertyBlock(block);
					draw.SetPropertyBlock(block);
				}
				var matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
				var b = mesh.bounds;
				for (int i = 0; i < 8; i++)
				{
					var p = matrix.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
						(i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
					if (any) bounds.Encapsulate(p);
					else bounds = new Bounds(p, Vector3.zero);
					any = true;
				}
			}

			if (!any || !ExtractionStowFit.TryFit(N(bounds.center), N(bounds.size), second, pack, out var fit)) return false;
			Length = fit.Length;
			_fit = fit;
			_pivot = N(bounds.center);
			_start = new V(fit.Side * .06f, -.04f, .305f);
			_facing = System.Numerics.Quaternion.CreateFromAxisAngle(V.UnitX, 1.08f) * fit.Rotation;
			if (held)
			{
				var pos = frame.InverseTransformPoint(model.transform.position + model.transform.rotation * bounds.center);
				if (pos.sqrMagnitude > 1.21f) return false;
				_start = N(pos);
				var r = Quaternion.Inverse(frame.rotation) * model.transform.rotation;
				_facing = new System.Numerics.Quaternion(r.x, r.y, r.z, r.w);
			}
			group.localPosition = U(fit.Offset);
			var q = fit.Rotation;
			group.localRotation = new Quaternion(q.X, q.Y, q.Z, q.W);
			BuildWebbing(frame, layer, fit);

			// Commit only once a complete replacement is ready. Keep all LODs
			// of the original hidden even when the filming camera cuts away.
			foreach (var source in sources)
			{
				if (source == null || source.forceRenderingOff || source is not (MeshRenderer or SkinnedMeshRenderer) ||
				    !source.transform.IsChildOf(model.transform)) continue;
				if (held && ExternalSkin(source, model)) continue;
				_hidden.Add(source);
				source.forceRenderingOff = true;
			}
			_frame.SetActive(true);
			if (held) Animate(chest, 0f, null, null, 0);
			return true;
		}

		private static bool ExternalSkin(Renderer r, GameObject model) =>
			r is SkinnedMeshRenderer skin && skin.rootBone != null && !skin.rootBone.IsChildOf(model.transform);

		internal void Show(bool visible, bool firstPerson = false)
		{
			if (_group != null && _group.gameObject.activeSelf != visible)
				_group.gameObject.SetActive(visible);
			// The shoulder ribbon crosses the near plane during the handoff.
			// Keep it on the exterior copy only, even as the view changes.
			bool exterior = visible && !firstPerson;
			if (_band != null && _band.activeSelf != exterior) _band.SetActive(exterior);
		}

		internal void Animate(Transform chest, float phase, SlingHands hands, Transform[] arms, int first)
		{
			var frame = _frame.transform;
			if (frame.parent != chest) frame.SetParent(chest, false);
			var motion = new SlingMotion(_fit, _start, _facing, phase);
			var q = motion.Rotation;
			_group.localRotation = new Quaternion(q.X, q.Y, q.Z, q.W);
			_group.localPosition = U(motion.Centre - V.Transform(_pivot, q));
			UpdateStrip(_fit, motion);
			InMotion = phase < 1f;
			if (arms != null && InMotion)
				hands?.Pose(arms, first, frame, motion, _fit.Side, _start, _facing);
		}

		private static HashSet<Renderer> LowerLevels(GameObject model)
		{
			var lower = new HashSet<Renderer>();
			foreach (var group in model.GetComponentsInChildren<LODGroup>(true))
			{
				if (!group.enabled) continue;
				var levels = group.GetLODs();
				for (int i = 1; i < levels.Length; i++)
					foreach (var r in levels[i].renderers) lower.Add(r);
				if (levels.Length > 0)
					foreach (var r in levels[0].renderers) lower.Remove(r);
			}
			return lower;
		}

		// A narrow, rolled strip with separate faces. A camera-facing line
		// would turn edge-on or flip as DuckCam passes the rider.
		private const int Steps = 28;

		private void UpdateStrip(ExtractionStowFit fit, SlingMotion? motion)
		{
			var v = _strip;
			Vector3 Sample(float u) => U(fit.Webbing(u, motion));

			var across = Vector3.right;
			for (int i = 0; i <= Steps; i++)
			{
				float u = i * (7f / Steps);
				var centre = Sample(u);
				var tangent = (Sample(u + .05f) - Sample(u - .05f)).normalized;
				var width = Vector3.ProjectOnPlane(across, tangent);
				if (width.sqrMagnitude < .0001f) width = Vector3.Cross(tangent, Vector3.up);
				across = width.normalized;
				int j = i * 4;
				v[j] = v[j + 3] = centre - across * .015f;
				v[j + 1] = v[j + 2] = centre + across * .015f;
			}
			_ribbon.vertices = v;
			if (motion.HasValue)
			{
				_ribbon.RecalculateBounds();
				_ribbon.RecalculateNormals();
			}
		}

		private void BuildWebbing(Transform frame, int layer, ExtractionStowFit fit)
		{
			_strip = new Vector3[(Steps + 1) * 4];
			var tri = new int[Steps * 12];
			for (int i = 0; i < Steps; i++)
			{
				int j = i * 4;
				for (int face = 0; face < 2; face++)
				{
					int k = i * 12 + face * 6, a = j + 2 * face;
					tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 4;
					tri[k + 3] = a + 1; tri[k + 4] = a + 5; tri[k + 5] = a + 4;
				}
			}
			var mesh = _ribbon = new Mesh { name = "TSC shoulder webbing" };
			_owned.Add(mesh);
			UpdateStrip(fit, null);
			mesh.triangles = tri;
			mesh.RecalculateNormals();
			var band = _band = new GameObject(mesh.name) { layer = layer };
			band.transform.SetParent(frame, false);
			band.AddComponent<MeshFilter>().sharedMesh = mesh;
			band.AddComponent<MeshRenderer>().sharedMaterial =
				HoistVisual.GetMaterial(new Color(.17f, .165f, .132f), 0f, .12f);
		}

		private static V N(Vector3 p) => new(p.x, p.y, p.z);
		private static Vector3 U(V p) => new(p.X, p.Y, p.Z);

		internal void RestoreSources()
		{
			foreach (var source in _hidden)
				if (source != null) source.forceRenderingOff = false;
			_hidden.Clear();
		}

		public void Dispose()
		{
			if (_frame != null)
			{
				_frame.SetActive(false);
				Object.Destroy(_frame);
			}
			RestoreSources();
			foreach (var mesh in _owned)
				if (mesh != null) Object.Destroy(mesh);
			_owned.Clear();
		}
	}
}
