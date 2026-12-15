using UnityEngine;
using V = System.Numerics.Vector3;
using Q = System.Numerics.Quaternion;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// These joints belong to ArmSkin only. The controller and the networked
// player continue their normal hands transition under the visual clip.
internal sealed class SlingHands
{
	private readonly Hand _left = new(), _right = new();
	internal void Reset() => _left.Ready = _right.Ready = false;

	internal static void SettleReach(Transform[] bones, Quaternion facing, bool left, float blend)
	{
		var upper = bones[(int)FultonSkeleton.Side(FultonBone.LUpperarm, left)];
		var lower = bones[(int)FultonSkeleton.Side(FultonBone.LForearm1, left)];
		var palm = bones[(int)FultonSkeleton.Side(FultonBone.LPalm, left)];
		Vector3 shoulder = upper.position, elbow = lower.position, wrist = palm.position;
		float high = Mathf.Max(wrist.y, elbow.y) - shoulder.y;
		float amount = blend * SlingMotion.Ease(high, -.08f, .08f);
		if (amount <= 0f) return;
		var down = shoulder + facing * new Vector3(left ? -.035f : .035f, -.22f, .30f);
		var target = Vector3.Lerp(wrist, down, amount);
		var pole = Vector3.Lerp(elbow - shoulder, facing * new Vector3(left ? -.19f : .19f, -.28f, -.08f), amount);
		Reach(upper, lower, palm, target, pole, palm.rotation);
	}

	private static void Reach(Transform upper, Transform lower, Transform palm, Vector3 target, Vector3 pole, Quaternion turn)
	{
		var shoulder = upper.position;
		var elbow = lower.position;
		float a = (elbow - shoulder).magnitude, b = (palm.position - elbow).magnitude;
		if (a < .01f || b < .01f) return;
		var bend = U(FultonBodySolver.TwoBone(N(shoulder), N(target), a, b, N(pole), out var end));
		upper.rotation = Quaternion.FromToRotation(elbow - shoulder, bend - shoulder) * upper.rotation;
		lower.rotation = Quaternion.FromToRotation(palm.position - lower.position, U(end) - bend) * lower.rotation;
		palm.rotation = turn;
	}

	internal void Pose(Transform[] bones, int first, Transform frame, SlingMotion pose, int side, V start, Q facing)
	{
		_left.Place(true, side < 0, bones, first, frame, pose, start, facing);
		_right.Place(false, side > 0, bones, first, frame, pose, start, facing);
	}

	private sealed class Hand
	{
		internal bool Ready;
		private Vector3 _offset;
		private Quaternion _turn;
		private readonly Quaternion[] _digits = new Quaternion[15];

		internal void Place(bool left, bool guide, Transform[] bones, int first, Transform frame,
			SlingMotion pose, V start, Q facing)
		{
			float weight = pose.Contact(guide);
			if (weight <= 0f) return;
			int i = (int)FultonSkeleton.Side(FultonBone.LUpperarm, left) - first;
			var upper = bones[i];
			var lower = bones[i + 1];
			var palm = bones[i + 4];
			if (upper == null || lower == null || palm == null) return;
			int digits = i + 5;
			if (!Ready)
			{
				// Record the actual wrist relative to the first mesh sample so
				// different animations, glove sizes and pivots all start in place.
				// A late slot mesh can first appear halfway through the arc.
				// Establish contact at that sample instead of replaying the gap.
				if (pose.Phase > .10f)
				{
					start = pose.Centre;
					facing = pose.Rotation;
				}
				var inv = Quaternion.Inverse(frame.rotation * U(facing));
				_offset = inv * (palm.position - frame.TransformPoint(U(start)));
				_turn = inv * palm.rotation;
				for (int j = 0; j < 15; j++) _digits[j] = bones[digits + j].localRotation;
				Ready = true;
			}
			var rotation = frame.rotation * U(pose.Rotation);
			var goal = frame.TransformPoint(U(pose.Centre)) + rotation * _offset;
			var target = Vector3.Lerp(palm.position, goal, weight);
			var turn = Quaternion.Slerp(palm.rotation, rotation * _turn, weight);
			// Keep the bend on the original side and leave the twist bones alone.
			float bias = SlingMotion.Ease(pose.Phase, .04f, .35f) * weight;
			var pole = lower.position - upper.position + frame.right * ((left ? -.045f : .045f) * bias);
			Reach(upper, lower, palm, target, pole, turn);
			for (int j = 0; j < 15; j++)
			{
				// Start opening the fingers just before the wrist separates.
				float t = (guide ? .50f : .075f) + (4 - j / 3) * .015f;
				float open = .62f * SlingMotion.Ease(pose.Phase, t, t + .17f);
				var joint = bones[digits + j];
				var relaxed = U(FultonSkeleton.LocalRotation((FultonBone)(first + digits + j)));
				joint.localRotation = Quaternion.Slerp(joint.localRotation,
					Quaternion.Slerp(_digits[j], relaxed, open), weight);
			}
		}
	}

	private static Vector3 U(V v) => new(v.X, v.Y, v.Z);
	private static Quaternion U(Q q) => new(q.X, q.Y, q.Z, q.W);
	private static V N(Vector3 v) => new(v.x, v.y, v.z);
}
