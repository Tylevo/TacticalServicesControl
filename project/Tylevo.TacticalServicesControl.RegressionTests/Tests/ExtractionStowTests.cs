using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class ExtractionStowTests
{
	private static readonly Vector3 Pivot = new(-.34f, .15f, .62f);

	private static ExtractionStowFit Fit(Vector3 size, bool second = false, bool pack = true)
	{
		AssertEx.True(ExtractionStowFit.TryFit(Pivot, size, second, pack, out var result));
		return result;
	}

	[RegressionTest]
	private static void StowCorrectsAnOffsetPivotWithAnyLongAxisAndKeepsTheOriginalLength()
	{
		foreach (float length in new[] { .44f, .92f, 1.54f })
		foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
		{
			var fit = Fit(new Vector3(.08f) + axis * (length - .08f));
			Vector3 Place(float t) => fit.Offset + Vector3.Transform(Pivot + axis * t, fit.Rotation);
			AssertEx.True(Vector3.Distance(Place(0), fit.Centre) < 1e-5f);
			AssertEx.Near(length, Vector3.Distance(Place(length / 2), Place(-length / 2)), 1e-5f);
			AssertEx.True(Vector3.Dot(Vector3.Transform(axis, fit.Rotation), fit.Axis) > .9999f);
			AssertEx.True(fit.Axis.Y > .96f);
		}
		AssertEx.True(Fit(new Vector3(.08f, .21f, 1.54f)).Centre.Y < Fit(new Vector3(.08f, .21f, .92f)).Centre.Y);
	}

	[RegressionTest]
	private static void TwoSlotsClearEachOtherAndFollowThePackState()
	{
		var size = new Vector3(.09f, .24f, 1.28f);
		var left = Fit(size);
		var right = Fit(size, true);
		AssertEx.True(left.Centre.X < 0 && right.Centre.X > 0);
		AssertEx.True(left.Centre.Z < 0 && right.Centre.Z < 0);
		AssertEx.True(Fit(size, true, false).Centre.X < right.Centre.X);
		for (int i = -10; i <= 10; ++i)
		{
			float t = i * size.Z / 20f;
			AssertEx.True(Vector3.Distance(left.Centre + t * left.Axis, right.Centre + t * right.Axis) > size.X);
		}
	}

	[RegressionTest]
	private static void BothWebbingEndsLandWithinEachMeshAndTheCurveStaysOnItsOwnShoulder()
	{
		foreach (bool second in new[] { true, false })
		foreach (bool pack in new[] { true, false })
		foreach (float length in new[] { .32f, .95f, 1.55f })
		{
			var fit = Fit(new Vector3(.07f, length, .16f), second, pack);
			foreach (int i in new[] { 0, 7 })
			{
				Vector3 local = Vector3.Transform(fit.Webbing(i) - fit.Offset, Quaternion.Conjugate(fit.Rotation)) - Pivot;
				AssertEx.True(Math.Abs(local.X) < 1e-5f && Math.Abs(local.Z) < 1e-5f && Math.Abs(local.Y) < length * .5f);
			}
			for (int i = 0; i <= 28; i++)
			{
				float t = .25f * i;
				AssertEx.True(fit.Webbing(t).X * fit.Side > .1f);
				AssertEx.True((fit.Webbing(t + .05f) - fit.Webbing(t - .05f)).Length() > .0001f);
			}
		}
	}

	[RegressionTest]
	private static void ChestRelativeStowFollowsTheBodyThroughBendsAndAirborneTurns()
	{
		var fit = Fit(new Vector3(.085f, .205f, 1.38f));
		var input = new FultonBodyInput();
		var output = new FultonBodyOutput();
		int s = (int)FultonBone.Spine3;
		var bind = FultonSkeleton.BindRotation(FultonBone.Spine3);
		foreach (float yaw in new[] { 0f, 90f, 220f })
		foreach (float lean in new[] { 0f, HoistBodyPose.MaxLean })
		{
			HoistBodyPose.Fill(input, new Vector3(35f, 57f, -142f), Vector3.UnitY, yaw, lean, Vector3.UnitZ);
			FultonBodySolver.Solve(input, output);
			for (int i = -5; i <= 5; i++)
			{
				var chest = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .3f * i) *
				            output.WorldRotation[s] * Quaternion.Conjugate(bind);
				var at = output.WorldPosition[s] + i * new Vector3(3f, 1.4f, -5f);
				var centre = at + Vector3.Transform(fit.Offset, chest) + Vector3.Transform(Pivot, chest * fit.Rotation);
				var local = Vector3.Transform(centre - at, Quaternion.Conjugate(chest));
				AssertEx.True(Vector3.Distance(local, fit.Centre) < .0001f);
			}
		}
	}

	[RegressionTest]
	private static void UnloadedAndInvalidBoundsLeaveTheNativeModelAlone()
	{
		foreach (var size in new[] { Vector3.Zero, new Vector3(0, .4f, -1f), new Vector3(float.NaN), new Vector3(10f) })
			AssertEx.False(ExtractionStowFit.TryFit(Pivot, size, false, false, out _));
		AssertEx.False(ExtractionStowFit.TryFit(new Vector3(float.NaN), Vector3.One, true, true, out _));
	}
}
