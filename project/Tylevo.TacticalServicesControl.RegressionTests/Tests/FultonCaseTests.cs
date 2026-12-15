using System.Numerics;
using System.Text.Json;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class FultonCaseTests
{
	[RegressionTest]
	private static void OnlyTheHarnessCaseCarriesTheVest()
	{
		string sequence = FultonWindAndWinchTests.Read("project/Tylevo.TacticalServicesControl.Fulton/Fulton/FultonSequence.cs");
		AssertEx.Contains("_harness.Pack(_kit.HarnessCase.Tray,", sequence);
		AssertEx.True(!sequence.Contains("_harness.Pack(_kit.Root"), "no harness in the launch tube");
		string start = FultonWindAndWinchTests.Between(sequence, "private void LaunchAirdrop()", "private FultonIngress PlanIngress(");
		FultonWindAndWinchTests.AssertBefore(start, "PackHarness();", "_chute = CreateKitParachute(_kit);");
		AssertEx.Contains("_kit.HarnessCase?.Land(landed);", sequence);
		using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project/Tylevo.TacticalServicesControl.Fulton/CopyToOutput/assets/content/fulton/fulton_props.json")));
		var box = doc.RootElement.GetProperty("assets").GetProperty("Case");
		var parts = box.GetProperty("parts").EnumerateArray().ToDictionary(e => e.GetProperty("name").GetString()!);
		foreach (string key in new[] { "Body", "Lid", "CatchLeft", "CatchRight" })
			AssertEx.True(parts[key].GetProperty("mesh").GetProperty("vertexCount").GetInt32() > 30, key);
		var anchor = box.GetProperty("anchors").GetProperty("Tray").GetProperty("position");
		AssertEx.Near(FultonCaseMotion.TrayHeight, anchor[1].GetSingle(), .0001f, "tray anchor matches the packed vest");
	}

	[RegressionTest]
	private static void EitherCasePositionKeepsTheCanisterAndPickupDistinct()
	{
		foreach (int side in new[] { -1, 1 })
		{
			Vector3 centre = FultonCaseMotion.Centre(side);
			Vector3 tube = Vector3.UnitZ * FultonDonning.KitDistance;
			Vector3 position = tube + Vector3.Transform(FultonCaseMotion.InKit(side), Quaternion.Conjugate(FultonDonning.FacingInKit));
			AssertEx.True(Vector3.Distance(centre, position) < .0001f, "same case in game and blender");
			AssertEx.True(Vector3.Distance(centre, tube) > .57f, "space between the loads");
			AssertEx.Near(FultonDonning.KitDistance, centre.Length(), .0001f, "standing reach preserved");
			AssertEx.True(Vector3.Distance(Vector3.Transform(tube, FultonCaseMotion.Carry(FultonDonning.GrabAt, side)), centre) < .0001f,
				"both straps come from the case");
			AssertEx.True(Vector3.Distance(Vector3.Transform(tube, FultonCaseMotion.Carry(3, side)), tube) < .0001f, "back toward the line");
		}
		AssertEx.Near(-119, FultonCaseMotion.Catch(.24f, false), .001f, "second latch has cleared");
		AssertEx.Equal(0f, FultonCaseMotion.Lid(.22f));
		AssertEx.True(FultonCaseMotion.Lid(.49f) > 85, "unobstructed before the webbing rises");
		AssertEx.True(FultonCaseMotion.TakeWeight > FultonDonning.GrabAt, "allow time for the second grip to close");
	}

	[RegressionTest]
	private static void FoldedDeliveryMeshFitsInsideTheClosedHousing()
	{
		using var stream = File.OpenRead(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist", HoistDeliveryClip.FileName));
		var clip = new HoistDeliveryClip(stream);
		var sample = clip.At(FultonRescueMotion.Start);
		var parts = sample.A.Parts;
		var pivot = parts[Array.FindIndex(clip.Parts, g => g.Name == "Harness • Link")].Position;
		var frame = new FultonDonFrame();
		var mesh = new List<Vector3>();
		for (int i = 0; i < parts.Length; i++)
		{
			var g = clip.Parts[i];
			if (!parts[i].Visible || !(g.Name.StartsWith("Harness ") || g.Name.StartsWith("Seat "))) continue;
			for (int j = 0; j < g.Points.Length; j++)
			{
				var p = g.Points[j];
				for (int k = 0; k < g.Delta.Length; k++) p += sample.Weight(g.Offset + k) * g.Delta[k][j];
				mesh.Add(parts[i].Position + Vector3.Transform(p * parts[i].Scale, parts[i].Rotation));
			}
		}
		AssertEx.True(mesh.Count > 1000, "checking the moving hoist mesh");
		foreach (int side in new[] { -1, 1 })
		{
			var kit = FultonMotionKit.Level(side);
			kit.CaseSide = side;
			FultonStandingMotion.SuitUp.Sample(0f, kit, frame);
			FultonRescueMotion.Lift(frame, pivot, out var rest, out var folded, out var flat);
			float low = float.MaxValue, high = float.MinValue;
			foreach (var p in mesh)
			{
				var v = rest + Vector3.Transform(folded * p, flat);
				low = Math.Min(low, v.Y);
				high = Math.Max(high, v.Y);
			}
			AssertEx.Near(FultonCaseMotion.Floor, low, .002f, "back pad on tray liner");
			AssertEx.True(high - low < .16f, "harness is stored horizontally");
			for (int k = 0; k <= 126; k++)
			{
				float t = k / 60f;
				FultonStandingMotion.SuitUp.Sample(t, kit, frame);
				FultonRescueMotion.Lift(frame, pivot, out var origin, out var scale, out var turn);
				if (t <= FultonCaseMotion.TakeWeight)
				{
					AssertEx.Equal(rest, origin, "lid and hand approach cannot lift the vest");
					AssertEx.Equal(folded, scale);
					AssertEx.Equal(flat, turn);
					if (k > 0) continue;
				}
				var local = Quaternion.Conjugate(FultonCaseMotion.Yaw(side)) * FultonCaseMotion.Carry(t, side);
				foreach (var p in mesh)
				{
					var v = Vector3.Transform(origin + Vector3.Transform(scale * p, turn), local) - kit.Ground;
					if (v.Y > .48f) continue;
					AssertEx.True(v.Y >= FultonCaseMotion.Floor && Math.Abs(v.X) < .222f && Math.Abs(v.Z) < .182f,
						"webbing remains inside the liner until clear of the rim");
				}
				if (k == 126)
				{
					AssertEx.True(origin.Length() < .001f, "handoff to hoist");
					AssertEx.Equal(Vector3.One, scale);
					AssertEx.Equal(Quaternion.Identity, turn);
				}
			}
		}
	}

	[RegressionTest]
	private static void PickupPausesAtTheRimAndKeepsTheClipWindow()
	{
		foreach (float extra in new[] { 0f, .25f, .6f, FultonCaseMotion.Extra })
		{
			float last = 0f;
			for (int i = 1; i <= 540; i++)
			{
				float elapsed = i / 60f;
				float t = FultonCaseMotion.Clock(elapsed, extra);
				AssertEx.True(t > last && t <= elapsed + .0001f, "continuous suit clock");
				last = t;
			}
			AssertEx.Near(FultonDonning.Duration, FultonCaseMotion.Clock(FultonDonning.Duration + extra, extra), .0001f);
		}
		float atRim = FultonCaseMotion.Clock(2.24f, FultonCaseMotion.Extra);
		float adjusted = FultonCaseMotion.Clock(2.49f, FultonCaseMotion.Extra);
		AssertEx.True(adjusted - atRim < .06f, "the supporting hand gets a beat at the rim");
	}

	[RegressionTest]
	private static void SharedCaseOpensToFourSeparateBaysWithoutMovingThePickup()
	{
		using var file = File.OpenRead(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project/Tylevo.TacticalServicesControl.Fulton/CopyToOutput/assets/content/fulton/fulton_props.json"));
		using var doc = JsonDocument.Parse(file);
		var bag = doc.RootElement.GetProperty("assets").GetProperty("Case");
		var anchors = bag.GetProperty("anchors");
		var parts = bag.GetProperty("parts").EnumerateArray().ToDictionary(e => e.GetProperty("name").GetString()!);
		static Vector3 Position(JsonElement item)
		{
			var p = item.GetProperty("position");
			return new(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle());
		}

		var pivot = Position(parts["Lid"]);
		AssertEx.Near(FultonCaseMotion.HingeDepth, pivot.Z, .0001f);
		AssertEx.Near(FultonCaseMotion.HingeHeight, pivot.Y, .0001f);
		foreach (int side in new[] { -1, 1 })
		{
			string slot = side > 0 ? "Left" : "Right";
			var lower = Position(anchors.GetProperty("Lower" + slot));
			AssertEx.Equal(FultonCaseMotion.PrimaryBay(side), lower);
			var pickup = FultonCaseMotion.BagInKit(side) + Vector3.Transform(lower, FultonCaseMotion.TurnInKit(side));
			AssertEx.True(Vector3.Distance(pickup, FultonCaseMotion.InKit(side)) < .0001f, "the live harness stays under the hands");

			var upper = anchors.GetProperty("Upper" + slot);
			var r = upper.GetProperty("rotation");
			var closed = new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle());
			var open = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
			var far = pivot + Vector3.Transform(Position(upper) - pivot, open);
			AssertEx.True(Vector3.Distance(far, lower + Vector3.UnitZ * (2f * pivot.Z)) < .0001f, "the far tray lies flat");
			AssertEx.True(Vector3.Transform(Vector3.UnitY, open * closed).Y > .9999f, "the two rear harnesses face up");
		}

		var mesh = parts["Folded"].GetProperty("mesh");
		AssertEx.True(mesh.GetProperty("vertexCount").GetInt32() > 1000, "stock the other three bays with a packed harness");
		var points = mesh.GetProperty("positions").EnumerateArray().Select(x => x.GetSingle()).ToArray();
		for (int i = 0; i < points.Length; i += 3)
			AssertEx.True(MathF.Abs(points[i]) < .223f && points[i + 1] > .085f &&
				points[i + 1] < pivot.Y && MathF.Abs(points[i + 2]) < .20f, "packed webbing clears the liner, walls and seam");
	}
}
