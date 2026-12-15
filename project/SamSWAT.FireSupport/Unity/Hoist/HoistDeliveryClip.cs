using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Read-only winch and case takes from export_delivery.py. Frames start at zero.</summary>
internal sealed class HoistDeliveryClip
{
	public const string FileName = "hoist_delivery.bin";
	public const int Frames = 738;
	public const int CaseFrames = 870;
	// The winch already lowered the kit while the player approached. Start at the reach.
	public const int Start = 42;
	public const int Catch = 78;
	public const int SeatStart = 209;
	public const int SeatEnd = 252;
	// The winch take adds waist and leg fitting after the chest cinch.
	public const int FittingStart = 285;
	public const int FittingFrames = 306;
	public const int WaistClick = 339;
	public const int LeftClick = 419;
	public const int RightClick = 491;
	public const int LeftPull = 523;
	public const int RightPull = 543;
	public const int Check = 561;
	public const int FittingEnd = FittingStart + FittingFrames;
	public const int Click = 366 + FittingFrames;
	public const int Transfer = 382 + FittingFrames;
	public const int End = 414 + FittingFrames;
	public const float Seconds = (End - Start) / 60f;
	public const float ClickTime = (Click - Start) / 60f;

	public static float FrameAt(float seconds) => Math.Clamp(Start + seconds * 60f, Start, End);

	public static float Blend(float frame, float from, float to)
	{
		float t = Math.Clamp((frame - from) / (to - from), 0f, 1f);
		return t * t * (3f - 2f * t);
	}

	public sealed class Geometry
	{
		public readonly string Name, Material;
		public bool WinchFitting => Name.StartsWith("Fitting • ", StringComparison.Ordinal);
		public bool OriginalLoop => Name.StartsWith("Seat • Loop", StringComparison.Ordinal)
			|| Name.StartsWith("Seat • SpanLeg", StringComparison.Ordinal);
		public readonly Vector3 Color;
		public readonly Vector3[] Points, Normals;
		public readonly Vector2[] UV;
		public readonly int[] Indices, Fitted;
		public readonly Vector3[][] Delta;
		public readonly int Offset;

		internal Geometry(BinaryReader r, int offset, bool fromCase)
		{
			Name = Text(r);
			Material = Text(r);
			Require(Material is "HarnessAtlas" or "HookAtlas" or "SeatAtlas" or "solid");
			Color = ReadVector(r);
			int vertices = Count(r, 1, 30000);
			int indices = Count(r, 3, 150000);
			int shapes = Count(r, 0, 64);
			Require((long)vertices * shapes * 12 <= r.BaseStream.Length - r.BaseStream.Position);
			Require(indices % 3 == 0);
			Offset = offset;
			Points = new Vector3[vertices];
			Normals = new Vector3[vertices];
			UV = new Vector2[vertices];
			for (int i = 0; i < vertices; i++)
			{
				Points[i] = ReadVector(r);
				Normals[i] = ReadVector(r);
				UV[i] = new Vector2(Number(r), Number(r));
			}

			Indices = new int[indices];
			for (int i = 0; i < indices; i++)
			{
				Indices[i] = Count(r, 0, vertices - 1);
			}

			int fitted = Count(r, 0, vertices);
			Require(fitted == 0 || fitted == vertices);
			Fitted = new int[fitted];
			for (int i = 0; i < fitted; i++)
			{
				Fitted[i] = Count(r, 0, 200000);
			}

			Delta = new Vector3[shapes][];
			for (int k = 0; k < shapes; k++)
			{
				Delta[k] = new Vector3[vertices];
				for (int j = 0; j < vertices; j++)
				{
					Delta[k][j] = ReadVector(r);
				}
			}
			if (fromCase && shapes > 0) MotionSource = FindMotionSources();
		}

		// Exported seams split vertices for their UVs and normals. Only positions
		// with the same motion in every channel may share a cloth calculation.
		internal readonly int[] MotionSource = Array.Empty<int>();

		private int[] FindMotionSources()
		{
			var source = new int[Points.Length];
			var first = new Dictionary<Vector3, int>(Points.Length);
			for (int i = 0; i < Points.Length; i++)
			{
				source[i] = i;
				if (!first.TryGetValue(Points[i], out int previous))
				{
					first.Add(Points[i], i);
					continue;
				}

				int j = 0;
				while (j < Delta.Length && Delta[j][previous] == Delta[j][i]) j++;
				if (j == Delta.Length) source[i] = previous;
			}
			return source;
		}

		// Mono does not reliably inline System.Numerics vector operators here.
		// Keep the exported channel order and accumulate the three coordinates directly.
		internal Vector3 Deform(int vertex, float[] weights)
		{
			Vector3 p = Points[vertex];
			for (int j = 0; j < weights.Length; j++)
			{
				ref readonly Vector3 d = ref Delta[j][vertex];
				float weight = weights[j];
				p.X += d.X * weight;
				p.Y += d.Y * weight;
				p.Z += d.Z * weight;
			}
			return p;
		}
	}

	public readonly struct TransformKey
	{
		public readonly Vector3 Position, Scale;
		public readonly Quaternion Rotation;
		public readonly bool Visible;

		public TransformKey(BinaryReader r)
		{
			Position = ReadVector(r);
			Rotation = ReadRotation(r);
			Scale = ReadVector(r);
			Visible = Count(r, 0, 1) != 0;
		}
	}

	public sealed class Key
	{
		public readonly Vector3 Pelvis, Eye, HookTop, CaseAngles;
		public readonly Quaternion View;
		public readonly Quaternion[] Bones = new Quaternion[FultonSkeleton.Count];
		public readonly TransformKey[] Parts;
		public readonly float[] Weights;

		internal Key(BinaryReader r, Geometry[] geometry, int weights, bool fromCase)
		{
			Pelvis = ReadVector(r);
			for (int i = 0; i < Bones.Length; i++)
			{
				Bones[i] = ReadRotation(r);
			}

			Eye = ReadVector(r);
			View = ReadRotation(r);
			if (fromCase) CaseAngles = ReadVector(r);
			else HookTop = ReadVector(r);
			Parts = new TransformKey[geometry.Length];
			Weights = new float[weights];
			for (int i = 0; i < Parts.Length; i++)
			{
				Parts[i] = new TransformKey(r);
				Geometry g = geometry[i];
				for (int j = 0; j < g.Delta.Length; j++)
				{
					float v = Number(r);
					Require(v >= -1f && v <= 1f);
					Weights[g.Offset + j] = v;
				}
			}
		}
	}

	public readonly struct Sample
	{
		public readonly Key A, B;
		public readonly float T;
		public Sample(Key[] keys, float frame)
		{
			int i = (int)frame;
			A = keys[i];
			B = keys[Math.Min(i + 1, keys.Length - 1)];
			T = frame - i;
		}

		public Vector3 HookTop => Vector3.Lerp(A.HookTop, B.HookTop, T);
		public Vector3 CaseAngles => Vector3.Lerp(A.CaseAngles, B.CaseAngles, T);
		public Vector3 Eye => Vector3.Lerp(A.Eye, B.Eye, T);
		public Quaternion View => Quaternion.Slerp(A.View, B.View, T);
		public float Weight(int i) => A.Weights[i] + (B.Weights[i] - A.Weights[i]) * T;

		public void WinchCamera(out Vector3 eye, out Quaternion view)
		{
			eye = Eye;
			view = View;
			// The deep leg bend can show the horizon behind the rider. Ease the
			// pitch back around a point between the eyes and the working hands.
			Vector3 forward = Vector3.Transform(Vector3.UnitZ, view);
			const float degrees = 180f / MathF.PI;
			float excess = MathF.Atan2(-forward.Y, forward.Z) * degrees - 115f;
			if (excess <= 0f) return;
			float correction = excess * excess / (excess + 21f);
			view = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -correction / degrees) * view);
			eye += .35f * (forward - Vector3.Transform(Vector3.UnitZ, view));
		}

		// Write local rotations on the live skeleton. The game owns bone lengths and the
		// first-person ribcage correction. Rebuild the parent rotations needed by WriteTurn.
		public void Pose(FultonBodyOutput output, Vector3 feet, Quaternion facing, float weight, bool keepGrip = false)
		{
			Vector3 pelvis = feet + Vector3.Transform(Vector3.Lerp(A.Pelvis, B.Pelvis, T), facing);
			Quaternion wristTurn = Quaternion.Identity;
			Vector3 wrist = Vector3.Zero;
			if (keepGrip)
			{
				// Interpolate the contact point in world space. Blending the shoulder and
				// elbow rotations alone makes the fist travel in an arc up the cable.
				const int palm = (int)FultonBone.RPalm;
				Vector3 offset = FultonBodySolver.GripCentreInPalm(false);
				Vector3 live = output.WorldPosition[palm] + Vector3.Transform(offset, output.WorldRotation[palm]);
				Vector3 keyed = offset;
				Quaternion turn = Quaternion.Identity;
				for (int i = palm; i >= 0; i = (int)FultonSkeleton.Parent((FultonBone)i))
				{
					var q = Quaternion.Slerp(A.Bones[i], B.Bones[i], T);
					keyed = Vector3.Transform(keyed, q);
					if (i > 0) keyed += output.Places[i];
					turn = q * turn;
				}
				keyed = pelvis + Vector3.Transform(keyed, facing);
				wristTurn = Quaternion.Normalize(Quaternion.Slerp(output.WorldRotation[palm], facing * turn, weight));
				wrist = Vector3.Lerp(live, keyed, weight) - Vector3.Transform(offset, wristTurn);
			}

			output.PelvisPosition = Vector3.Lerp(output.PelvisPosition, pelvis, weight);
			for (int i = 0; i < FultonSkeleton.Count; i++)
			{
				Quaternion local = Quaternion.Slerp(A.Bones[i], B.Bones[i], T);
				if (i == 0)
				{
					local = facing * local;
				}

				output.Local[i] = Quaternion.Normalize(Quaternion.Slerp(output.Local[i], local, weight));
			}
			FultonBodySolver.Forward(output, FultonBone.Pelvis, (FultonBone)(FultonSkeleton.Count - 1));
			if (keepGrip) PlaceWrist(output, wrist, wristTurn);
		}

		internal static void PlaceWrist(FultonBodyOutput pose, Vector3 target, Quaternion turn)
		{
			const int upper = (int)FultonBone.RUpperarm, lower = (int)FultonBone.RForearm1, palm = (int)FultonBone.RPalm;
			Vector3 shoulder = pose.WorldPosition[upper];
			Vector3 elbow = pose.WorldPosition[lower];
			Vector3 wrist = pose.WorldPosition[palm];
			float a = Vector3.Distance(shoulder, elbow), b = Vector3.Distance(elbow, wrist);
			if (a < .01f || b < .01f) return;
			Vector3 bend = FultonBodySolver.TwoBone(shoulder, target, a, b, elbow - shoulder, out Vector3 reached);
			// Preserve forearm twist and the authored elbow side. Only swing the two links.
			Quaternion arm = FultonBodyMath.FromTo(Vector3.Normalize(elbow - shoulder), Vector3.Normalize(bend - shoulder))
				* pose.WorldRotation[upper];
			Quaternion forearm = FultonBodyMath.FromTo(Vector3.Normalize(wrist - elbow), Vector3.Normalize(reached - bend))
				* pose.WorldRotation[lower];
			pose.Local[upper] = Quaternion.Normalize(Quaternion.Conjugate(pose.WorldRotation[(int)FultonBone.RCollarbone]) * arm);
			pose.Local[lower] = Quaternion.Normalize(Quaternion.Conjugate(arm) * forearm);
			FultonBodySolver.Forward(pose, FultonBone.RUpperarm, FultonBone.RForearm3);
			pose.Local[palm] = Quaternion.Normalize(Quaternion.Conjugate(pose.WorldRotation[(int)FultonBone.RForearm3]) * turn);
			FultonBodySolver.Forward(pose, FultonBone.RPalm, FultonBone.RDigit53);
		}
	}

	public readonly Geometry[] Parts;
	public readonly Key[] Keys;
	public readonly float[][] Cues;
	public Sample At(float frame) => new(Keys, Math.Clamp(frame, 0, Keys.Length - 1));

	public HoistDeliveryClip(Stream stream, bool fromCase = false)
	{
		using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
		Require(stream.Length <= (fromCase ? 32 : 16) * 1024 * 1024);
		Require(Encoding.ASCII.GetString(r.ReadBytes(8)) == (fromCase ? "TSCFUL01" : "TSCDON03"));
		Keys = new Key[fromCase ? CaseFrames : Frames];
		Cues = fromCase ? Array.Empty<float[]>() : new float[3][];
		Require(r.ReadInt32() == Keys.Length);
		Parts = new Geometry[Count(r, 1, 180)];
		for (int i = 0; i < FultonSkeleton.Count; i++)
		{
			Require(Text(r) == FultonSkeleton.Name((FultonBone)i));
		}

		int weights = 0;
		for (int i = 0; i < Parts.Length; i++)
		{
			Parts[i] = new Geometry(r, weights, fromCase);
			weights += Parts[i].Delta.Length;
		}

		for (int i = 0; i < Keys.Length; i++)
		{
			Keys[i] = new Key(r, Parts, weights, fromCase);
		}

		for (int i = 0; i < Cues.Length; i++)
		{
			float[] clip = Cues[i] = new float[Count(r, 1, 48000)];
			for (int j = 0; j < clip.Length; j++)
			{
				clip[j] = r.ReadInt16() / 32768f;
			}
		}

		Require(stream.Position == stream.Length);
	}

	private static void Require(bool condition)
	{
		if (!condition)
		{
			throw new InvalidDataException("Invalid TSC harness delivery data or skeleton.");
		}
	}

	private static int Count(BinaryReader r, int min, int max)
	{
		int v = r.ReadInt32();
		Require(v >= min && v <= max);
		return v;
	}

	private static string Text(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(Count(r, 1, 160)));
	private static float Number(BinaryReader r)
	{
		float v = r.ReadSingle();
		Require(float.IsFinite(v) && Math.Abs(v) < 100f);
		return v;
	}

	private static Vector3 ReadVector(BinaryReader r) => new(Number(r), Number(r), Number(r));

	private static Quaternion ReadRotation(BinaryReader r)
	{
		var q = new Quaternion(Number(r), Number(r), Number(r), Number(r));
		Require(Math.Abs(q.LengthSquared() - 1f) < 0.001f);
		return Quaternion.Normalize(q);
	}
}
