using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;
using System.Text.Json;

internal static class HoistDeliveryTests
{
	private static readonly string FilePath = Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
		"project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist", HoistDeliveryClip.FileName);

	private static HoistDeliveryClip Load()
	{
		using var file = File.OpenRead(FilePath);
		return new HoistDeliveryClip(file);
	}

	[RegressionTest]
	private static void AuthoredHookAndCableMeetAtEverySample()
	{
		HoistDeliveryClip clip = Load();
		int hook = Array.FindIndex(clip.Parts, g => g.Material == "HookAtlas");
		int link = Array.FindIndex(clip.Parts, g => g.Name.EndsWith(" Link", StringComparison.Ordinal));
		AssertEx.True(hook >= 0 && link >= 0, "hook and link have geometry");
		AssertEx.True(clip.Parts[link].Material == "HarnessAtlas" && clip.Parts.Any(g => g.Material == "SeatAtlas"), "v2 materials");
		for (int i = 0; i < clip.Keys.Length; i++)
		{
			var key = clip.Keys[i];
			var h = key.Parts[hook];
			Vector3 top = h.Position + Vector3.Transform(Vector3.UnitY * HoistBodyPose.RingBelowHookTop, h.Rotation);
			AssertEx.True(h.Visible && Vector3.Distance(top, key.HookTop) < .0001f, $"cable end at {i}");
			if (i >= HoistDeliveryClip.Click)
			{
				var l = key.Parts[link];
				Vector3 ring = l.Position + Vector3.Transform(new Vector3(.02575f, -.178f, .299f), l.Rotation);
				AssertEx.True(Vector3.Distance(h.Position, ring) < .001f, $"seated at {i}");
			}
		}
	}

	[RegressionTest]
	private static void DeliveryPlaysInThePlayersFrameAndReturnsTheRig()
	{
		HoistDeliveryClip clip = Load();
		AssertEx.Equal((float)HoistDeliveryClip.Click, HoistDeliveryClip.FrameAt(HoistDeliveryClip.ClickTime));
		AssertEx.Equal((float)HoistDeliveryClip.End, HoistDeliveryClip.FrameAt(100));
		Vector3 feet = new(941f, -35f, 96f);
		var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.7f);
		var pose = new FultonBodyOutput();
		Array.Fill(pose.Local, Quaternion.Identity);
		for (float f = HoistDeliveryClip.Start; f <= HoistDeliveryClip.End; f += .5f)
		{
			var sample = clip.At(f);
			sample.Pose(pose, feet, facing, 1f);
			AssertEx.True(Vector3.Distance(pose.PelvisPosition, feet) < 1.4f, "local animation stays at the pickup");
			AssertEx.True(pose.WorldRotation.All(q => Math.Abs(q.LengthSquared() - 1f) < 0.001f), "all world rotations are normalized");
		}

		var catchFrame = clip.At(HoistDeliveryClip.Catch);
		Vector3 sight = Vector3.Transform(Vector3.UnitZ, catchFrame.View);
		AssertEx.True(sight.Z > .8f && sight.Y < 0f, "the first-person view looks toward the harness");
		pose.PelvisPosition = feet;
		clip.At(HoistDeliveryClip.End).Pose(pose, Vector3.Zero, Quaternion.Identity, 0f);
		AssertEx.Equal(feet, pose.PelvisPosition);
	}

	[RegressionTest]
	private static void WinchCameraKeepsHandsAndStrapSocketsInView()
	{
		var clip = Load();
		var pose = new FultonBodyOutput();
		Array.Fill(pose.Local, Quaternion.Identity);
		for (int i = 0; i < pose.Places.Length; ++i)
			pose.Places[i] = FultonSkeleton.LocalPosition((FultonBone)i);
		var sockets = Enumerable.Range(0, clip.Parts.Length)
			.Where(i => clip.Parts[i].Name.Contains("• Socket", StringComparison.Ordinal)).ToArray();
		AssertEx.Equal(3, sockets.Length);
		static float Pitch(Quaternion rotation)
		{
			var d = Vector3.Transform(Vector3.UnitZ, rotation);
			return MathF.Atan2(-d.Y, d.Z) * (180f / MathF.PI);
		}
		for (int frame = HoistDeliveryClip.Start; frame <= HoistDeliveryClip.End; frame++)
		{
			var sample = clip.At(frame);
			sample.WinchCamera(out var eye, out var view);
			AssertEx.True(Pitch(view) <= 129f && Vector3.Distance(eye, sample.Eye) < .12f, $"winch view at {frame}");
			if (Pitch(sample.View) <= 115f)
			{
				AssertEx.Equal(sample.View, view);
				AssertEx.Equal(sample.Eye, eye);
			}
			if (frame is not (HoistDeliveryClip.WaistClick or HoistDeliveryClip.LeftClick or HoistDeliveryClip.RightClick
				or HoistDeliveryClip.LeftPull or HoistDeliveryClip.RightPull)) continue;
			void Check(Vector3 point, string part)
			{
				var local = Vector3.Transform(point - eye, Quaternion.Inverse(view));
				AssertEx.True(local.Z > 0f && MathF.Abs(local.Y) < local.Z * MathF.Tan(25f * MathF.PI / 180f)
					&& MathF.Abs(local.X) < local.Z * MathF.Tan(37f * MathF.PI / 180f), $"{part} at {frame}");
			}
			sample.Pose(pose, Vector3.Zero, Quaternion.Identity, 1f);
			Check(pose.WorldPosition[(int)FultonBone.LPalm], "left hand");
			Check(pose.WorldPosition[(int)FultonBone.RPalm], "right hand");
			foreach (int i in sockets) Check(sample.A.Parts[i].Position, clip.Parts[i].Name);
		}
	}

	[RegressionTest]
	private static void EachAnimatedStrapMapsToTheMatchingWornMesh()
	{
		HoistDeliveryClip clip = Load();
		using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(FilePath)!, "hoist_props_v2.json")));
		int total = 0;
		foreach (string assembly in new[] { "Harness", "Seat" })
		{
			foreach (var item in file.RootElement.GetProperty("assets").GetProperty(assembly).GetProperty("parts").EnumerateArray())
			{
				string name = assembly + " • " + item.GetProperty("name").GetString();
				var part = clip.Parts.Single(g => g.Name == name);
				var mesh = item.GetProperty("mesh");
				int count = mesh.GetProperty("vertexCount").GetInt32();
				AssertEx.Equal(part.Points.Length, part.Fitted.Length, name);
				AssertEx.True(part.Fitted.All(index => index >= 0 && index < count), "all corners mapped for " + name);
				total++;
			}
		}
		AssertEx.Equal(total, clip.Parts.Count(g => g.Fitted.Length > 0));
		AssertEx.True(clip.Parts.Where(g => g.Name.Contains("Strap") || g.Name.Contains("Loop")).All(g => g.Delta.Length >= 5),
			"the soft motion was exported");
	}

	[RegressionTest]
	private static void EachLegFollowsItsOwnSectionWithoutChasingAPocket()
	{
		foreach (bool left in new[] { true, false })
		{
			HoistBandFit.LoopFrame(left, out Vector3 centre, out Vector3 axis);
			Vector3 side = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ));
			Vector3 front = Vector3.Cross(axis, side);
			Vector3 at = centre + side * .124f + axis * .018f;
			var sparse = new HoistLoopContour(new[] { at }, centre, axis, 1f);
			AssertEx.True(Vector3.Distance(sparse.Apply(at), at) < 1e-6f, "keep the made loop without measurements");
			var pants = new List<Vector3> { centre + side * .32f, new(float.NaN) };
			for (int i = 0; i < 240; i++)
			{
				float a = 2f * MathF.PI * i / 240f;
				pants.Add(centre + side * (.1f * MathF.Cos(a)) + front * (.135f * MathF.Sin(a)));
			}
			float scale = HoistBandFit.MeasureLoop(pants, centre, axis);
			var contour = new HoistLoopContour(pants, centre, axis, scale);
			Vector3 edge = contour.Apply(at) - centre;
			float depth = Vector3.Dot(contour.Apply(centre + front * .124f) - centre, front);
			AssertEx.True(depth > Vector3.Dot(edge, side) + .012f, "the oval survives a pocket outlier");
			AssertEx.Near(.018f, Vector3.Dot(edge, axis), .00001f, "keep the loop width");
		}
	}

	[RegressionTest]
	private static void LiftLoadsTheTorsoOnceAndTheShinsFollow()
	{
		var balance = HoistBodyPoseV2.Balance();
		foreach (int fps in new[] { 30, 60, 144 })
		{
			var motion = new HoistBodyMotionV2(balance, 0f);
			// Both riders see the same deterministic gusts. Isolate the winch impulse.
			var steady = new HoistBodyMotionV2(balance, 0f);
			motion.BeginLift();
			AssertEx.Equal(0f, motion.Pitch, "no instantaneous rotation");
			float peak = 0f;
			for (int i = 0; i < fps * 8; i++)
			{
				motion.Step(Vector3.UnitY, 0f, 1f / fps);
				steady.Step(Vector3.UnitY, 0f, 1f / fps);
				float pull = motion.Pitch - steady.Pitch;
				float lag = motion.LagPitch - steady.LagPitch;
				if (i == 1) AssertEx.True(lag > 0f && lag < pull, "feet lag the chest");
				peak = MathF.Max(peak, MathF.Abs(pull));
			}
			AssertEx.True(peak > 1f && peak < 2.5f && MathF.Abs(motion.Pitch - steady.Pitch) < .2f,
				$"bounded, damped pull at {fps} fps, peak {peak}, residual {motion.Pitch - steady.Pitch}");
		}
	}

	[RegressionTest]
	private static void GripStaysAroundTheBlockDuringTransfer()
	{
		HoistDeliveryClip clip = Load();
		var input = new FultonBodyInput();
		var output = new FultonBodyOutput();
		var balance = HoistBodyPoseV2.Balance();
		var motion = new HoistBodyMotionV2(balance, 0f);
		Vector3 ride = HoistBodyPose.RingOverFeet(Vector3.Zero, 0f, HoistBodyPoseV2.Hang(balance)) +
			Vector3.UnitY * (HoistBodyPose.RingBelowHookTop + .12f);
		float worst = 0f;
		for (int i = HoistDeliveryClip.Transfer; i <= HoistDeliveryClip.End; i++)
		{
			var sample = clip.At(i);
			float t = HoistDeliveryClip.Blend(i, HoistDeliveryClip.Transfer, HoistDeliveryClip.End);
			Vector3 top = Vector3.Lerp(sample.HookTop, ride, t);
			HoistBodyPoseV2.Fill(input, top, Vector3.UnitY, motion, Vector3.UnitZ);
			input.TorsoWeight = input.LegWeight = input.ArmWeight = 1f;
			FultonBodySolver.Solve(input, output);
			sample.Pose(output, top - sample.HookTop, Quaternion.Identity, 1f - t, keepGrip: t > 0f);
			int palm = (int)FultonBone.RPalm;
			Vector3 grip = Vector3.Transform(FultonBodySolver.GripCentreInPalm(false), output.WorldRotation[palm]);
			for (int j = palm; j > 0; j = (int)FultonSkeleton.Parent((FultonBone)j))
			{
				int parent = (int)FultonSkeleton.Parent((FultonBone)j);
				grip += Vector3.Transform(output.Places[j], output.WorldRotation[parent]);
			}
			Vector3 offset = grip + output.PelvisPosition - top;
			float radial = new Vector2(offset.X, offset.Z).Length();
			AssertEx.True(offset.Y < -.06f && offset.Y > -.15f, $"fist stays below the cable at {i}, offset {offset}");
			worst = MathF.Max(worst, radial);
		}
		AssertEx.True(worst < .027f, $"fist centre stays on block, worst {worst * 1000f:0.0} mm");
	}

	[RegressionTest]
	private static void WaistAndLegFittingsCloseInOrderAndHoldThroughTheLift()
	{
		var clip = Load();
		AssertEx.Equal(4, clip.Parts.Count(g => g.OriginalLoop));
		AssertEx.Near(11.3f, HoistDeliveryClip.Seconds, .0001f, "live pickup starts at the reach");
		foreach (var (suffix, click) in new[] {
			(".002", HoistDeliveryClip.WaistClick), ("", HoistDeliveryClip.LeftClick),
			(".001", HoistDeliveryClip.RightClick) })
		{
			int socket = Array.FindIndex(clip.Parts, g => g.Name == "Fitting • Socket" + suffix);
			int blade = Array.FindIndex(clip.Parts, g => g.Name == "Fitting • Latch blade" + suffix);
			AssertEx.True(socket >= 0 && blade >= 0, "fitting has both halves");
			float Gap(int frame)
			{
				var p = clip.Keys[frame].Parts;
				AssertEx.True(p[socket].Visible && p[blade].Visible, "fitting is visible");
				return Vector3.Distance(p[socket].Position, p[blade].Position);
			}
			AssertEx.True(Gap(HoistDeliveryClip.FittingStart) > .1f, "buckles start apart");
			if (click != HoistDeliveryClip.WaistClick)
				AssertEx.True(Gap(click == HoistDeliveryClip.LeftClick ? HoistDeliveryClip.WaistClick
					: HoistDeliveryClip.LeftClick) > .1f, "each loop waits for its own pickup");
			for (int f = click; f <= HoistDeliveryClip.End; f++)
				AssertEx.True(Gap(f) < .025f, $"buckle stays seated at {f}");
		}
		foreach (string side in new[] { "L", "R" })
		{
			var sling = clip.Parts.Single(g => g.Name == "Fitting • Sling " + side);
			AssertEx.True(sling.WinchFitting && sling.Delta.Length > 0, "sling has moving webbing");
			AssertEx.True(Enumerable.Range(sling.Offset, sling.Delta.Length).Any(j =>
				Math.Abs(clip.Keys[HoistDeliveryClip.Check].Weights[j] -
					clip.Keys[HoistDeliveryClip.FittingStart].Weights[j]) > .05f), "cloth changes shape");
		}
	}

	[RegressionTest]
	private static void BadClipIsRejectedBeforeMakingUnityObjects()
	{
		using var invalid = new MemoryStream(new byte[128]);
		try
		{
			_ = new HoistDeliveryClip(invalid);
		}
		catch (InvalidDataException)
		{
			return;
		}
		throw new Exception("An invalid clip was accepted.");
	}
}
