using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The prefab's OpenDoor clip only operates the left door. Slide the two
// right-side render meshes together without changing raid collision.
internal sealed class HoistCabinDoor
{
	private readonly Transform _near, _far;
	private readonly Vector3 _nearClosed, _farClosed;
	private float _travel;

	private HoistCabinDoor(Transform near, Transform far)
	{
		_near = near;
		_far = far;
		_nearClosed = near.localPosition;
		if (far != null) _farClosed = far.localPosition;
	}

	internal static HoistCabinDoor Find(Transform body)
	{
		if (body == null) return null;
		var door = body.Find("b_vhc_body/b_vhc_door_r");
		if (door == null || (door.localPosition - new Vector3(1.265f, -1.862f, .489f)).sqrMagnitude > .001f) return null;
		var near = door.Find("SKM_VH_BlackHawk_SlidingDoorR_LOD0");
		var far = door.Find("SKM_VH_BlackHawk_SlidingDoorR_LOD1");
		static bool Visible(Transform part) => part != null && part.gameObject.activeInHierarchy
			&& part.TryGetComponent<Renderer>(out var skin) && skin.enabled;
		if (near == null || (!Visible(near) && !Visible(far))) return null;
		return new HoistCabinDoor(near, far);
	}

	internal void Slide(float travel)
	{
		if (_travel == travel) return;
		_travel = travel;
		// The panel parent is Z-up. Local +Y runs aft.
		Vector3 offset = Vector3.up * travel;
		if (_near != null) _near.localPosition = _nearClosed + offset;
		if (_far != null) _far.localPosition = _farClosed + offset;
	}
}
