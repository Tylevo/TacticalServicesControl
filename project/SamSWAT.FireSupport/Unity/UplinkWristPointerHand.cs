using System;
using EFT;
using RootMotion.FinalIK;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class UplinkWristPointerHand
{
	private const float RaiseSeconds = 0.30f;
	private const float LowerSeconds = 0.24f;
	private const float FollowSeconds = 0.05f;
	private const float TipRadius = 0.0105f;
	private const float HoverGap = 0.010f;
	private const float TouchGap = 0.0008f;
	private const float CursorClearance = 0.018f;
	private const int IndexKnuckle = 3;
	private const int IndexEnd = 5;
	private const int LittleKnuckle = 12;

	// EXO-7 finger bends, in thumb-to-little-finger order.
	private static readonly float[] s_curl = { 0f, 35f, 30f, 6f, 8f, 4f, 80f, 95f, 55f, 85f, 95f, 55f, 88f, 90f, 50f };
	private static readonly Quaternion[] s_exoThumbRest =
	{
		new(-0.580607f, -0.327340f, 0.034504f, 0.744683f),
		new(0.011859f, 0.000139f, 0.079063f, 0.996799f),
		new(-0.013258f, 0.017207f, 0.157384f, 0.987299f)
	};
	private static HandRig s_rig;
	private static UavDeviceController s_owner;
	private static Vector2 s_cursor;
	private static float s_raise;
	private static float s_tapAt = float.NegativeInfinity;
	private static int s_updateFrame = -1;
	private static int s_poseFrame = -1;
	private static bool s_stopped;

	internal static bool IsPosing(UavDeviceController controller) =>
		ReferenceEquals(s_owner, controller) && s_poseFrame == Time.frameCount;

	internal static void Reset()
	{
		s_owner = null;
		s_raise = 0f;
		s_tapAt = float.NegativeInfinity;
		s_updateFrame = -1;
		s_poseFrame = -1;
	}

	internal static void RestoreDigits() => s_rig?.RestoreDigits();

	internal static void Apply(Player player, IKSolverLimb solver, float wristWeight)
	{
		if (s_stopped || PluginSettings.WristUplinkPointerHand?.Value != true ||
		    player.PointOfView != EPointOfView.FirstPerson || wristWeight <= 0f || solver == null ||
		    player.HandsController is not UavDeviceController controller || !controller.CanMoveScreenToWrist ||
		    !UplinkArmTabletController.TryGetWristPicture(controller, out Transform screen,
			    out UplinkTabletPlacement picture, out SkinnedMeshRenderer hands))
		{
			Reset();
			return;
		}

		try
		{
			if (!ReferenceEquals(s_owner, controller))
			{
				Reset();
				s_owner = controller;
			}

			if (s_updateFrame != Time.frameCount)
			{
				s_updateFrame = Time.frameCount;
				bool follow = controller.TryGetWristPointer(out Vector2 cursor, out float tapAt);
				float step = Time.unscaledDeltaTime;
				if (follow)
				{
					s_cursor = s_raise <= 0f ? cursor : Vector2.Lerp(s_cursor, cursor, 1f - Mathf.Exp(-step / FollowSeconds));
					s_tapAt = tapAt;
				}
				s_raise = Mathf.MoveTowards(s_raise, follow ? 1f : 0f, step / (follow ? RaiseSeconds : LowerSeconds));
			}

			Transform palm = solver.bone3?.transform;
			Transform shoulder = solver.bone1?.transform;
			Transform view = player.CameraPosition;
			if (s_raise <= 0f || palm == null || shoulder == null || view == null)
			{
				return;
			}

			if (s_rig == null || s_rig.Palm != palm || s_rig.Mesh != hands.sharedMesh)
			{
				s_rig = new HandRig(hands, palm);
				if (!s_rig.Ready)
				{
					TscDiagnostics.LogPhone("TSC wrist cursor hand: the right finger bones were not found on this outfit.");
				}
			}
			if (!s_rig.Ready)
			{
				return;
			}

			UplinkTabletFit.PointOnPicture(picture, s_cursor.x, s_cursor.y, out float x, out float y, out float z);
			Vector3 glass = screen.TransformPoint(new Vector3(x, y, z));
			Vector3 normal = Vector3.Dot(screen.forward, view.position - glass) >= 0f ? screen.forward : -screen.forward;
			Vector3 acrossGlass = Vector3.ProjectOnPlane(view.up - 0.55f * view.right, normal).normalized;
			if (acrossGlass.sqrMagnitude < 0.001f)
			{
				return;
			}

			float tap = UplinkWristMath.PointerTapWeight(Time.unscaledTime - s_tapAt);
			Vector3 target = glass - acrossGlass * (CursorClearance * (1f - tap)) +
			                 normal * (TipRadius + Mathf.Lerp(HoverGap, TouchGap, tap));
			Quaternion palmRotation = Quaternion.LookRotation(acrossGlass - 0.65f * normal, view.up) * s_rig.InverseBasis;
			Vector3 tipOffset = Quaternion.Inverse(palm.rotation) * palm.TransformVector(s_rig.TipOffset);
			Vector3 palmTarget = target - palmRotation * tipOffset;
			float weight = UplinkWristMath.Weight(s_raise) * wristWeight;
			Vector3 position = Vector3.Lerp(palm.position, palmTarget, weight);
			Quaternion rotation = Quaternion.Slerp(palm.rotation, palmRotation, weight);
			Vector3 elbowHint = view.TransformDirection(new Vector3(0.15f, -1f, 0.05f));
			Vector3 bend = Vector3.Cross(elbowHint, position - shoulder.position).normalized;
			SolveHand(solver, position, rotation, bend);
			s_rig.PoseDigits(weight);
			s_poseFrame = Time.frameCount;
		}
		catch (Exception ex)
		{
			RestoreDigits();
			Reset();
			s_stopped = true;
			FireSupportPlugin.LogSource.LogWarning($"TSC wrist cursor hand stopped after a pose error. {ex}");
		}
	}

	private static void SolveHand(IKSolverLimb solver, Vector3 position, Quaternion rotation, Vector3 bend)
	{
		Transform target = solver.target;
		Vector3 originalPosition = solver.IKPosition;
		Quaternion originalRotation = solver.IKRotation;
		float positionWeight = solver.IKPositionWeight;
		float rotationWeight = solver.IKRotationWeight;
		IKSolverLimb.BendModifier modifier = solver.bendModifier;
		Vector3 originalBend = solver.bendNormal;
		try
		{
			solver.target = null;
			solver.SetIKPosition(position);
			solver.SetIKRotation(rotation);
			solver.IKPositionWeight = 1f;
			solver.IKRotationWeight = 1f;
			if (bend.sqrMagnitude > 0.001f)
			{
				solver.bendModifier = IKSolverLimb.BendModifier.Custom;
				solver.bendNormal = bend;
			}
			solver.OnUpdate();
		}
		finally
		{
			solver.target = target;
			solver.SetIKPosition(originalPosition);
			solver.SetIKRotation(originalRotation);
			solver.IKPositionWeight = positionWeight;
			solver.IKRotationWeight = rotationWeight;
			solver.bendModifier = modifier;
			solver.bendNormal = originalBend;
		}
	}

	private sealed class HandRig
	{
		internal readonly Mesh Mesh;
		internal readonly Transform Palm;
		internal readonly bool Ready;
		internal readonly Quaternion InverseBasis;
		internal readonly Vector3 TipOffset;
		private readonly Transform[] _digits = new Transform[s_curl.Length];
		private readonly Quaternion[] _pointing = new Quaternion[s_curl.Length];
		private readonly Quaternion[] _gameTurns = new Quaternion[s_curl.Length];
		private readonly Quaternion[] _posedTurns = new Quaternion[s_curl.Length];
		private bool _posed;

		internal HandRig(SkinnedMeshRenderer hands, Transform palm)
		{
			Mesh = hands.sharedMesh;
			Palm = palm;
			Transform[] bones = hands.bones;
			Matrix4x4[] bind = Mesh != null ? Mesh.bindposes : Array.Empty<Matrix4x4>();
			bool hasBindPose = bones != null && bones.Length == bind.Length;
			var offsets = new Vector3[_digits.Length];
			for (int i = 0; i < _digits.Length; i++)
			{
				string name = $"Base HumanRDigit{i / 3 + 1}{i % 3 + 1}";
				Transform parent = i % 3 == 0 ? palm : _digits[i - 1];
				Transform digit = parent.Find(name);
				if (digit == null)
				{
					return;
				}

				_digits[i] = digit;
				offsets[i] = digit.localPosition;
				Quaternion rest = i < s_exoThumbRest.Length ? s_exoThumbRest[i] : Quaternion.identity;
				int digitIndex = hasBindPose ? Array.IndexOf(bones, digit) : -1;
				int parentIndex = hasBindPose ? Array.IndexOf(bones, parent) : -1;
				if (digitIndex >= 0 && parentIndex >= 0)
				{
					rest = (bind[parentIndex] * bind[digitIndex].inverse).rotation;
				}
				_pointing[i] = rest * Quaternion.AngleAxis(s_curl[i], Vector3.forward);
			}

			Quaternion turn = Quaternion.identity;
			Vector3 tip = Vector3.zero;
			for (int i = IndexKnuckle; i <= IndexEnd; i++)
			{
				tip += turn * offsets[i];
				turn *= _pointing[i];
			}
			Vector3 forward = turn * Vector3.left;
			TipOffset = tip + forward * 0.018f;
			InverseBasis = Quaternion.Inverse(Quaternion.LookRotation(forward, offsets[IndexKnuckle] - offsets[LittleKnuckle]));
			Ready = true;
		}

		internal void PoseDigits(float weight)
		{
			for (int i = 0; i < _digits.Length; i++)
			{
				_gameTurns[i] = _digits[i].localRotation;
				_posedTurns[i] = Quaternion.Slerp(_gameTurns[i], _pointing[i], weight);
				_digits[i].localRotation = _posedTurns[i];
			}
			_posed = true;
		}

		internal void RestoreDigits()
		{
			if (!_posed)
			{
				return;
			}
			for (int i = 0; i < _digits.Length; i++)
			{
				Transform digit = _digits[i];
				if (digit != null && digit.localRotation == _posedTurns[i])
				{
					digit.localRotation = _gameTurns[i];
				}
			}
			_posed = false;
		}
	}
}
