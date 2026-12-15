using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;

internal static class FultonDressingTests
{
	private static HoistDeliveryClip Load()
	{
		using var input = File.OpenRead(Path.Combine(PilotPolicyTestFixture.RepositoryRoot,
			"project/Tylevo.TacticalServicesControl.Fulton/CopyToOutput/assets/content/fulton", FultonDressing.FileName));
		return new HoistDeliveryClip(input, fromCase: true);
	}

	[RegressionTest]
	private static void CaseClothSharesOnlyIdenticalMotionAcrossSeams()
	{
		var clip = Load();
		long original = 0, unique = 0;
		foreach (var geometry in clip.Parts)
		{
			if (geometry.Delta.Length == 0) continue;
			for (int i = 0; i < geometry.Points.Length; i++)
			{
				int source = geometry.MotionSource[i];
				AssertEx.True(source >= 0 && source <= i, "each copy reads an already posed vertex");
				original += geometry.Delta.Length;
				if (source == i)
				{
					unique += geometry.Delta.Length;
					continue;
				}
				AssertEx.Equal(geometry.Points[i], geometry.Points[source]);
				foreach (var channel in geometry.Delta)
					AssertEx.Equal(channel[i], channel[source]);
			}
		}
		AssertEx.True(unique * 2 < original, "shared strap vertices remove over half the channel work");

		foreach (float frame in new[] { 118.25f, 324.5f, 414.8f, 433.6f, 517f, 610.75f, 696f, 749.3f, 824f })
		{
			var sample = clip.At(frame);
			foreach (var geometry in clip.Parts)
			{
				var weights = new float[geometry.Delta.Length];
				if (weights.Length == 0) continue;
				for (int k = 0; k < weights.Length; k++) weights[k] = sample.Weight(geometry.Offset + k);
				var result = new Vector3[geometry.Points.Length];
				for (int i = 0; i < result.Length; i++)
				{
					int source = geometry.MotionSource[i];
					result[i] = source == i ? geometry.Deform(i, weights) : result[source];
					Vector3 expected = geometry.Points[i];
					for (int k = 0; k < weights.Length; k++)
						expected += geometry.Delta[k][i] * weights[k];
					AssertEx.True(Vector3.DistanceSquared(expected, result[i]) < 1e-12f, "original shape at every seam");
				}
			}
		}
	}

	[RegressionTest]
	private static void BothSidesReachTheCaseAndSeatEachBuckle()
	{
		var clip = Load();
		AssertEx.Equal(870, clip.Keys.Length);
		AssertEx.True(clip.Keys[43].CaseAngles.Z > 1.8f, "lid is open before reaching down");
		AssertEx.True(clip.Keys[0].CaseAngles.Z < .01f, "closed at delivery");
		AssertEx.Equal(0f, FultonCaseMotion.Unfold(0f, 0f));
		for (int i = 63; i < clip.Keys.Length; i++)
			AssertEx.Near(180f, FultonCaseMotion.Unfold(clip.Keys[i].CaseAngles.Z * 180f / MathF.PI, i),
				.001f, "the back tray stays flat through the whole pickup");
		int Find(string name) => Array.FindIndex(clip.Parts, p => p.Name == name);
		float Gap(int at, string suffix)
		{
			var p = clip.Keys[at].Parts;
			var a = p[Find("Fitting • Socket" + suffix)];
			var b = p[Find("Fitting • Latch blade" + suffix)];
			AssertEx.True(a.Visible && b.Visible, "case latch visible");
			return Vector3.Distance(a.Position, b.Position);
		}
		foreach (var (suffix, start, finish) in new[] { (".002",455,517), ("",517,611), (".001",611,696) })
		{
			AssertEx.True(Gap(start,suffix) > .09f, "each tab starts free");
			for (int i = finish; i <= FultonDressing.Release; i++)
				AssertEx.True(Gap(i,suffix) < .025f, $"seated at {i}");
		}
		AssertEx.True(!clip.Keys[0].Parts[Find("Fitting • Sling L")].Visible &&
			clip.Keys[323].Parts[Find("Fitting • Sling L")].Visible, "leg sling is open when the pads reach the shoulders");
		for (int i = 0; i < clip.Keys.Length; i++)
		{
			var p = clip.Keys[i].Parts;
			AssertEx.True(p[Find("Seat • LoopLeft")].Visible != p[Find("Fitting • Sling L")].Visible &&
				p[Find("Seat • LoopRight")].Visible != p[Find("Fitting • Sling R")].Visible,
				$"one sling on each side during the overhead transfer at {i}");
		}
		AssertEx.True(clip.Parts[Find("Harness • StrapRight")].Delta.Length >= 10, "cloth deformation");
		var right = Body();
		var left = Body();
		// Captured from the evaluated glove rig at the initial lift, inspection,
		// two clips, the draw and the centre check. Positions in player space.
		var contacts = new[]
		{
			(118, FultonBone.LPalm, new Vector3(0.31887f, 0.34243f, 0.22269f)),
			(118, FultonBone.RPalm, new Vector3(0.38224f, 0.34554f, 0.00594f)),
			(118, FultonBone.LDigit23, new Vector3(0.40560f, 0.21401f, 0.20093f)),
			(118, FultonBone.RDigit23, new Vector3(0.44097f, 0.19991f, 0.06101f)),
			(229, FultonBone.LDigit23, new Vector3(-0.09862f, 1.58355f, 0.49074f)),
			(229, FultonBone.RDigit23, new Vector3(0.11142f, 1.55229f, 0.50630f)),
			(611, FultonBone.LDigit23, new Vector3(-0.15433f, 0.79180f, 0.11150f)),
			(611, FultonBone.RDigit23, new Vector3(-0.11568f, 0.78898f, 0.13673f)),
			(696, FultonBone.LDigit23, new Vector3(0.13121f, 0.78782f, 0.13561f)),
			(696, FultonBone.RDigit23, new Vector3(0.17156f, 0.79441f, 0.10586f)),
			(757, FultonBone.LDigit23, new Vector3(-0.12885f, 0.80567f, 0.11006f)),
			(757, FultonBone.RDigit23, new Vector3(0.29683f, 0.74781f, 0.19408f)),
			(826, FultonBone.LDigit23, new Vector3(-0.09649f, 1.35934f, 0.21349f)),
			(826, FultonBone.RDigit23, new Vector3(0.07666f, 1.33156f, 0.21578f)),
		};
		float worst = 0;
		for (int i = 0; i < clip.Keys.Length; i++)
		{
			var sample = clip.At(i);
			FultonDressing.Pose(sample, right, Vector3.Zero, Quaternion.Identity, false, 1f);
			FultonDressing.Pose(sample, left, Vector3.Zero, Quaternion.Identity, true, 1f);
			foreach (var (a,b) in new[] { (FultonBone.LPalm,FultonBone.RPalm), (FultonBone.RPalm,FultonBone.LPalm),
				(FultonBone.LDigit23,FultonBone.RDigit23), (FultonBone.RDigit23,FultonBone.LDigit23) })
			{
				var p = right.WorldPosition[(int)a];
				p.X = -p.X;
				worst = MathF.Max(worst,Vector3.Distance(p,left.WorldPosition[(int)b]));
			}
			foreach (var (when, bone, reference) in contacts)
			{
				if (i != when) continue;
				float error = Vector3.Distance(right.WorldPosition[(int)bone], reference);
				AssertEx.True(error < .005f, $"{bone} at {i} deviates from Blender by {error * 1000f} mm");
			}
		}
		AssertEx.True(worst < .005f, $"left case mirrors hand and finger positions, error {worst}");
		static FultonBodyOutput Body()
		{
			var body = new FultonBodyOutput { Look = Vector3.UnitZ };
			for (int i=0;i<FultonSkeleton.Count;i++)
			{
				body.Places[i]=FultonSkeleton.LocalPosition((FultonBone)i);
				body.Local[i]=Quaternion.Identity;
			}
			return body;
		}
	}

	[RegressionTest]
	private static void FittingReservesTheTetherAndUsesTheSameSoundClock()
	{
		var tuning = FultonTimingPolicy.Defaults;
		float minimum = FultonDressing.RequiredSeconds(tuning);
		var flight = FultonFlightPlanner.Plan(tuning);
		foreach (int side in new[]{-1,1})
		{
			AssertEx.True(FultonDropPlanner.TryPlan(tuning, flight.CatchHeight, new Vector3(1.8f,0f,-.6f),
				side, out var drop, out string reason, catchOffsetZ: flight.CatchZ, minimumAfterLanding: minimum), reason);
			AssertEx.True(drop!.TotalPreCatchSeconds - drop.DeliverySeconds >= minimum - .001f,
				"the aircraft gives the player time to fit the harness before clip-in");
		}
		float brace = minimum - tuning.BraceLeadSeconds;
		float start = tuning.KitDeploySeconds + 2.5f;
		AssertEx.True(FultonClipInPolicy.Fits(start + FultonDressing.Release / 50,brace), "room for tether");
		foreach (float extra in new[]{0f,4f,FultonDressing.Extra})
		{
			int next=0, clicks=0;
			float previous=-1f;
			float duration=FultonDonning.Duration + extra;
			for (int i=0;i<=1000;i++)
			{
				float time=FultonDressing.Clock(duration * i / 1000, extra);
				float frame=FultonDressing.Frame(time);
				AssertEx.True(frame >= previous,"case timeline is monotone");
				previous=frame;
				while (FultonDressing.NextSound(time,ref next,out var sound))
					if (sound == FultonDonSound.Buckle) clicks++;
			}
			AssertEx.Equal(4,clicks);
			AssertEx.Near(869f,previous,.001f,"last frame");
			AssertEx.Near(FultonClipInPolicy.FromSuitUpAt,FultonDressing.Clock(duration-FultonDonning.OutSeconds,extra),.0001f,"handoff");
		}
	}
}
