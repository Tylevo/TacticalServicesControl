using System;
using UnityEngine;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;
using Q = System.Numerics.Quaternion;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The second load shares the drop transform and canopy with the balloon.
/// Its own ground height is applied as the risers unload at touchdown.</summary>
internal sealed class FultonHarnessCase
{
	private readonly Transform _root, _lid, _left, _right;
	private readonly Transform _bridle;
	private readonly Vector3 _offset, _junction;
	private readonly float _step;
	private bool _released;
	internal readonly Transform Tray;
	internal readonly int Side;
	internal Vector3 LiftPoint => _root.parent.TransformPoint(_junction);
	internal float Step => _step;
	internal float PlayTime { get; private set; }
	internal GameObject PackedVest { get; private set; }
	private readonly Transform[] _spares = new Transform[3];
	internal Vector3 Spare(int i) => _spares[i] != null ? _spares[i].position : Position;
	internal void Reserve(int i, bool taken)
	{
		if (_spares[i] != null && _spares[i].gameObject.activeSelf == taken) _spares[i].gameObject.SetActive(!taken);
	}
	internal Vector3 Position => _root.TransformPoint(U(FultonCaseMotion.PrimaryBay(Side)));

	private static Vector3 U(V p) => new(p.X, p.Y, p.Z);
	private static Quaternion U(Q q) => new(q.X, q.Y, q.Z, q.W);

	// Planning and packing must agree on the footprint, including the lid sweep.
	// Probe the two sides without instantiating models for rejected landing spots.
	internal static bool TryFindPlacement(Vector3 landing, Quaternion facing, Vector3 approach, out int side, out float step)
	{
		// Keep the route from the brace point to the arming handle open. The
		// case's right side in the player's frame is -Z in the canister's frame.
		int preferred = Vector3.Dot(approach - landing, facing * Vector3.forward) < -.05f ? -1 : 1;
		for (int i = 0; i < 2; i++)
		{
			side = i == 0 ? preferred : -preferred;
			Quaternion turn = facing * U(FultonCaseMotion.TurnInKit(side));
			Vector3 centre = landing + facing * U(FultonCaseMotion.BagInKit(side));
			if (!TryGround(centre, turn, landing.y, out float height)) continue;
			centre.y = height;
			// The rear tray reaches its highest point halfway over. Its carrying bail
			// extends past the fabric when it settles. Check that whole sweep.
			if (Physics.CheckBox(centre + turn * new Vector3(0f, FultonCaseMotion.HingeHeight + .246f, FultonCaseMotion.HingeDepth + .04f),
				new Vector3(.58f, .477f, .692f), turn, FultonSiteValidator.ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
			step = height - landing.y;
			return true;
		}
		side = 0;
		step = 0f;
		return false;
	}

	internal static FultonHarnessCase Create(Transform kit, Vector3 landing, Quaternion facing, bool airborne, Vector3 approach)
	{
		if (!TryFindPlacement(landing, facing, approach, out int side, out float step)) return null;
		var model = FultonPropLibrary.Instantiate("Case", "TSC Fulton harness case");
		if (model == null) return null;
		try
		{
			return new FultonHarnessCase(kit, model, side, step, airborne);
		}
		catch
		{
			Object.Destroy(model.Root);
			throw;
		}
	}

	// The host already checked the terrain. Repeating those checks on a
	// different machine can mirror the case or remove it altogether.
	internal static FultonHarnessCase ForObserver(Transform kit, int side, float step, bool airborne)
	{
		var model = FultonPropLibrary.Instantiate("Case", "TSC Fulton observed case");
		if (model == null) return null;
		try
		{
			var bag = new FultonHarnessCase(kit, model, side, step, airborne);
			var bay = model.Anchor(side > 0 ? "LowerLeft" : "LowerRight");
			var folded = model.Part("Folded");
			if (folded != null && bay != null)
				bag.PackedVest = Object.Instantiate(folded, bay, false).gameObject;
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton observed case attached side={side}, packed={bag.PackedVest != null}.");
			return bag;
		}
		catch
		{
			Object.Destroy(model.Root);
			throw;
		}
	}

	private static bool TryGround(Vector3 centre, Quaternion turn, float kitHeight, out float height)
	{
		// Sample both trays, including the outside edge and the far corners.
		// Rest the fabric on the high side instead of burying it in the slope.
		height = float.MinValue;
		float low = float.MaxValue;
		for (int x = -1; x <= 1; x++)
		for (int z = -1; z <= 1; z++)
		{
			var point = centre + turn * new Vector3(.49f * x, .12f, FultonCaseMotion.HingeDepth + .497f * z);
			if (!FultonSiteValidator.TryFindGround(point, out var floor, out var normal) ||
			    Mathf.Abs(floor.y - kitHeight) > .12f || Vector3.Angle(normal, Vector3.up) > 18f) return false;
			low = Mathf.Min(low, floor.y);
			height = Mathf.Max(height, floor.y);
		}
		return height - low <= .11f;
	}

	private void StockBays(FultonPropInstance model, Transform lid, int side)
	{
		// The live dressing clip supplies the fourth vest. All three static
		// instances share the frame-zero mesh and material, with no extra rigs.
		Transform spare = model.Part("Folded");
		if (spare == null)
		{
			FireSupportPlugin.LogSource?.LogWarning("TSC older Fulton case detected. Install the case assets from the current test patch.");
			return;
		}
		var lower = model.Anchor(side > 0 ? "LowerRight" : "LowerLeft");
		var upperLeft = model.Anchor("UpperLeft");
		var upperRight = model.Anchor("UpperRight");
		if (lower == null || upperLeft == null || upperRight == null)
			{
			FireSupportPlugin.LogSource?.LogWarning("TSC Fulton case has no spare bay anchors. Check fulton_props.json.");
			return;
		}
		spare.SetParent(lower, false);
		spare.localPosition = Vector3.zero;
		spare.localRotation = Quaternion.identity;
		// The two anchors were exported in the closed pose. Preserve that pose
		// when parenting them to the hinge before it starts moving.
		upperLeft.SetParent(lid, true);
		upperRight.SetParent(lid, true);
		_spares[0] = spare;
		_spares[1] = Object.Instantiate(spare, upperLeft, false);
		_spares[2] = Object.Instantiate(spare, upperRight, false);
	}

	private FultonHarnessCase(Transform kit, FultonPropInstance model, int side, float step, bool airborne)
	{
		Side = side;
		_step = step;
		_offset = U(FultonCaseMotion.BagInKit(side));
		_root = model.Root.transform;
		_root.SetParent(kit, false);
		_root.localRotation = U(FultonCaseMotion.TurnInKit(side));
		_root.localPosition = _offset + Vector3.up * (airborne ? 0 : step);
		_lid = model.Part("Lid");
		_left = model.Part("CatchLeft");
		_right = model.Part("CatchRight");
		Tray = model.Anchor("Tray");
		if (_lid == null || _left == null || _right == null || Tray == null || model.Anchor("Lift") == null)
			throw new InvalidOperationException("The harness case is missing a hinge, latch or tray.");
		StockBays(model, _lid, side);
		Vector3 pickup = U(FultonCaseMotion.PrimaryBay(side));
		_left.localPosition += pickup;
		_right.localPosition += pickup;
		// Keep the fallback vest flat on the liner during descent and lid release.
		FultonCaseMotion.Pickup(0f, V.Zero, Side, out var rest, out var rotation, out var scale);
		var fold = U(rotation);
		Tray.localRotation = fold * Quaternion.Inverse(U(FultonDonning.FacingInKit));
		Tray.localScale = new Vector3(scale.Z / FultonDonning.PackedSquash, scale.Y, scale.X / FultonDonning.PackedSquash);
		Tray.localPosition = pickup + U(rest) - fold * Vector3.up * (FultonDonning.PackedShoulderHeight * scale.Y);
		Open(0f);

		_junction = .63f * _offset + Vector3.up * 1.26f;
		if (!airborne) return;
		_bridle = new GameObject("Fulton drop bridle").transform;
		_bridle.SetParent(kit, false);
		Leg(Vector3.up * .7f);
		Vector3 lift = model.Anchor("Lift").localPosition;
		Leg(_offset + _root.localRotation * (lift + Vector3.right * .284f));
		Leg(_offset + _root.localRotation * (lift - Vector3.right * .284f));
		void Leg(Vector3 start)
		{
			Vector3 delta = _junction - start;
			var strap = FultonPropFactory.Primitive(PrimitiveType.Cylinder, "Drop riser", _bridle,
				(start + _junction) * .5f, Vector3.zero, new Vector3(.021f, delta.magnitude * .5f, .012f), FultonPropFactory.KitStrap);
			strap.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
		}
	}

	internal void Land(float sinceTouchdown)
	{
		if (sinceTouchdown < 0f) return;
		if (_bridle != null && _bridle.gameObject.activeSelf) _bridle.gameObject.SetActive(false);
		_root.localPosition = _offset + Vector3.up * _step;
	}

	internal void Open(float t)
	{
		// Once opened, a second player reaching into another bay must not close the lid.
		t = Mathf.Max(PlayTime, t);
		PlayTime = t;
		var take = FultonRescueHarness.Dressing;
		float frame = FultonDressing.Frame(t);
		var angles = take != null ? take.At(frame).CaseAngles * Mathf.Rad2Deg :
			new V(FultonCaseMotion.Catch(t, true), FultonCaseMotion.Catch(t, false), FultonCaseMotion.Lid(t));
		// The web pulls hang down after release. Keep the recorded timing.
		const float travel = 174f / 119f;
		_left.localRotation = Quaternion.Euler((Side < 0 ? angles.Y : angles.X) * travel, 0f, 0f);
		_right.localRotation = Quaternion.Euler((Side < 0 ? angles.X : angles.Y) * travel, 0f, 0f);
		float open = FultonCaseMotion.Unfold(angles.Z, take != null ? frame : t * 66f);
		_lid.localRotation = Quaternion.Euler(open, 0f, 0f);
		if ((take != null ? frame >= 11 : t >= .13f) && !_released)
		{
			_released = true;
			FultonSounds.Play(_root.gameObject, FultonSounds.BuckleClick, .65f, .7f, 12f);
		}
	}
}
