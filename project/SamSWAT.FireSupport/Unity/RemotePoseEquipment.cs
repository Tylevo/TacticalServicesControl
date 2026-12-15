using EFT;
using EFT.InventoryLogic;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// A remote player has two skeletons while a full pose plays. Equipment that
// uses a rigid socket instead of skin weights otherwise stays on the idle one.
internal sealed class RemotePoseEquipment : IDisposable
{
	private readonly Dictionary<Renderer, Transform> _anchors = new();
	private readonly Dictionary<Transform, Transform> _sockets = new();
	private readonly List<(SkinnedMeshRenderer mesh, Transform original, Transform visual)> _roots = new();
	private readonly List<(MeshRenderer source, MeshRenderer copy)> _rigid = new();
	private readonly List<Renderer> _hidden = new();
	private GameObject _held;
	private Transform _handRoot;

	internal void Bind(Player player, Transform[] bones, Dictionary<Transform, Transform> map)
	{
		var slots = player.PlayerBody?.SlotViews;
		if (slots == null) return;
		foreach (PlayerBody.SlotView view in slots.GetValuesEnumerator())
		{
			if (view == null) continue;
			var fallback = view.EquipmentSlot switch
			{
				EquipmentSlot.Headwear or EquipmentSlot.Eyewear or EquipmentSlot.FaceCover or EquipmentSlot.Earpiece => FultonBone.Head,
				EquipmentSlot.ArmorVest or EquipmentSlot.TacticalVest or EquipmentSlot.Backpack => FultonBone.Spine3,
				_ => FultonBone.None
			};
			if (fallback == FultonBone.None) continue;
			var anchor = bones[(int)fallback];
			if (view.Renderers != null)
				foreach (var r in view.Renderers) Register(r, anchor);
			if (view.Dresses != null)
				foreach (var dress in view.Dresses)
					if (dress != null && dress.Renderers != null)
						foreach (var r in dress.Renderers) Register(r, anchor);
			// Helmet add-ons can have their own renderers outside the dress list.
			if (view.Model != null && view.Model != player.gameObject && !bones[0].IsChildOf(view.Model.transform))
				foreach (var r in view.Model.GetComponentsInChildren<Renderer>(true)) Register(r, anchor);
		}
		foreach (var entry in _anchors)
		{
			if (entry.Key is not MeshRenderer src || src.forceRenderingOff) continue;
			var filter = src.GetComponent<MeshFilter>();
			if (filter == null || filter.sharedMesh == null) continue;
			var parent = Socket(src, src.transform, map);
			if (parent == null) continue;
			// Copy only the draw components. No inventory, colliders or equipment scripts.
			var visual = new GameObject("TSC observed " + src.name) { layer = src.gameObject.layer };
			visual.transform.SetParent(parent, false);
			visual.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
			var copy = visual.AddComponent<MeshRenderer>();
			copy.sharedMaterials = src.sharedMaterials;
			copy.shadowCastingMode = src.shadowCastingMode;
			copy.receiveShadows = src.receiveShadows;
			copy.enabled = src.enabled && src.gameObject.activeInHierarchy;
			if (src.HasPropertyBlock())
			{
				var block = new MaterialPropertyBlock();
				src.GetPropertyBlock(block);
				copy.SetPropertyBlock(block);
			}
			_rigid.Add((src, copy));
			src.forceRenderingOff = true;
		}
	}

	private void Register(Renderer r, Transform fallback)
	{
		if (r != null && (r is MeshRenderer || r is SkinnedMeshRenderer)) _anchors[r] = fallback;
	}

	internal Transform Socket(Renderer renderer, Transform original, Dictionary<Transform, Transform> map)
	{
		if (original == null || !_anchors.TryGetValue(renderer, out var fallback)) return null;
		if (map.TryGetValue(original, out var exact)) return exact;
		if (_sockets.TryGetValue(original, out var existing)) return existing;
		Transform owner = original.parent;
		while (owner != null && !map.ContainsKey(owner)) owner = owner.parent;
		if (owner == null) owner = fallback;
		var socket = new GameObject("TSC socket " + original.name).transform;
		socket.SetParent(map[owner], false);
		socket.localPosition = owner.InverseTransformPoint(original.position);
		socket.localRotation = Quaternion.Inverse(owner.rotation) * original.rotation;
		var a = owner.lossyScale;
		var b = original.lossyScale;
		static float Ratio(float value, float scale) => Mathf.Abs(scale) > .0001f ? value / scale : 1f;
		socket.localScale = new Vector3(Ratio(b.x, a.x), Ratio(b.y, a.y), Ratio(b.z, a.z));
		_sockets.Add(original, socket);
		return socket;
	}

	internal void BindRoot(SkinnedMeshRenderer mesh, Dictionary<Transform, Transform> map)
	{
		var original = mesh.rootBone;
		if (original == null) return;
		if (!map.TryGetValue(original, out var visual)) visual = Socket(mesh, original, map);
		if (visual == null) return;
		_roots.Add((mesh, original, visual));
		mesh.rootBone = visual;
	}

	internal void Draw(Player player)
	{
		foreach (var (src, copy) in _rigid)
		{
			if (copy == null) continue;
			copy.enabled = src != null && src.enabled && src.gameObject.activeInHierarchy;
		}
		// Fika may still draw the idle hands item while the replicated hands are
		// pulling a strap. A controller switch can also occur mid-take.
		var held = player.HandsController?.ControllerGameObject;
		var root = player.WeaponRoot?.Original;
		if (ReferenceEquals(_held, held) && ReferenceEquals(_handRoot, root)) return;
		RestoreHands();
		_held = held;
		_handRoot = root;
		var pelvis = player.PlayerBones?.Pelvis?.Original;
		if (pelvis == null) return;
		// Some observed controllers live on the player itself. In that case
		// only the narrower hand socket can safely be hidden.
		var item = held != null && !pelvis.IsChildOf(held.transform) ? held.transform : null;
		if (item != null) HideItem(item, pelvis);
		if (root != null && (item == null || !root.IsChildOf(item))) HideItem(root, pelvis);
	}

	private void HideItem(Transform root, Transform pelvis)
	{
		if (root == null || pelvis == null || pelvis.IsChildOf(root)) return;
		foreach (var r in root.GetComponentsInChildren<Renderer>(true))
		{
			if (r == null || r.forceRenderingOff || _anchors.ContainsKey(r) ||
			    !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
			_hidden.Add(r);
			r.forceRenderingOff = true;
		}
	}

	private void RestoreHands()
	{
		foreach (var r in _hidden)
			if (r != null) r.forceRenderingOff = false;
		_hidden.Clear();
	}

	public void Dispose()
	{
		RestoreHands();
		foreach (var (mesh, original, visual) in _roots)
			if (mesh != null && mesh.rootBone == visual) mesh.rootBone = original;
		foreach (var (src, copy) in _rigid)
		{
			if (copy != null) copy.enabled = false;
			if (src != null) src.forceRenderingOff = false;
		}
		// All socket objects belong to the visual skeleton and die with it.
		_rigid.Clear();
		_roots.Clear();
		_sockets.Clear();
		_anchors.Clear();
	}
}
