using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;

internal static class CargoMotionTests
{
	[RegressionTest]
	private static void OnlyTheMatchingCaseAndLidCanSeatOnTheCarrier()
	{
		Vector3 body = new(1.110495f, .79566f, .679466f);
		Vector3 lid = new(1.096293f, .79566f, .10864f);
		AssertEx.True(CargoCradle.Fits(body, lid), "loaded large green case fits without rescaling");
		foreach (Vector3 delta in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
		{
			AssertEx.True(!CargoCradle.Fits(body + delta * .006f, lid), "oversized body");
			AssertEx.True(!CargoCradle.Fits(body, lid - delta * .006f), "undersized lid");
		}
		AssertEx.True(!CargoCradle.Fits(lid, body), "reversed mesh pair");
		AssertEx.True(!CargoCradle.Fits(new Vector3(float.NaN), lid), "broken bounds");
	}

	[RegressionTest]
	private static void TheSlingBowsAwayFromTheLidAndKeepsItsLength()
	{
		foreach (int side in new[] { -1, 1 })
		foreach (int front in new[] { -1, 1 })
		for (int step = 0; step <= 20; ++step)
		{
			float slack = step / 20f;
			Vector3 anchor = new(side * .579f, .604f, front * .263f);
			Vector3 clevis = new(side * .62f, 1.554f - CargoCradle.BeamDrop * slack, front * .023f);
			Vector3 bend = CargoCradle.Bend(side, front, slack);
			Vector3 prev = anchor;
			float length = 0f;
			for (int i = 1; i <= 24; ++i)
			{
				float t = i / 24f;
				Vector3 current = Vector3.Lerp(anchor, clevis, t) + bend * (4f * t * (1f - t));
				AssertEx.True(current.X * side >= .579f, "sling clears the lid");
				length += Vector3.Distance(prev, current);
				prev = current;
			}
			AssertEx.Near(.981f, length, .005f, "slack must not stretch webbing");
		}
	}

	[RegressionTest]
	private static void WinchStopsOnGroundAndClosesBeforeLifting()
	{
		foreach (float y in new[] { 4f, 5.5f, 13f, 27.5f, 46f })
		foreach (bool loaded in new[] { false, true })
		{
			var m = new CargoMotion(y, loaded);
			AssertEx.Near(y, CargoMotion.LockHeight + m.Length, .0001f);
			foreach (bool returning in new[] { false, true })
			{
				float duration = m.Duration(returning);
				float old = returning ? 0f : 1f;
				for (int i = 0; i <= 500; ++i)
				{
					float t = duration * i / 500;
					float air = m.Airborne(t, returning);
					float open = m.Opening(t, returning);
					AssertEx.True(air >= 0 && air <= 1, "Load stayed in range");
					AssertEx.True(returning ? air >= old - .0001f : air <= old + .0001f, "Monotone travel");
					if (air > .0001f) AssertEx.Near(0f, open, .0001f, "No opening in flight");
					if (air > .0001f) AssertEx.Near(0f, CargoMotion.Lid(open, returning), .001f);
					if (CargoMotion.Lid(open, returning) > .001f)
					{
						AssertEx.Near(-151f, CargoMotion.Latch(open, true), .001f);
						AssertEx.Near(-151f, CargoMotion.Latch(open, false), .001f);
					}
					old = air;
				}
				AssertEx.Near(returning ? 1f : 0f, old, .0001f);
				AssertEx.Near(returning ? 0f : 1f, m.Opening(duration, returning), .0001f);
			}
		}
	}

	[RegressionTest]
	private static void SuspendedCaseSettlesOnASlopeBeforeTheTransferWindow()
	{
		foreach (float y in new[] { 4f, 7f, 17.2f, 46f })
		foreach (int fps in new[] { 24, 60, 144 })
		foreach (bool loaded in new[] { false, true })
		{
			var motion = new CargoMotion(y, loaded);
			var pivot = new Vector3(0f,y,0f);
			var unit = Vector3.Normalize(new Vector3(.15f,1f,.1f));
			var sim = new CargoSuspension(pivot, Vector3.UnitX * .31f);
			float dt = 1f / fps;
			float peak = 0;
			for (int i = 1; i <= (int)Math.Ceiling(motion.Duration(false) * fps); i++)
			{
				float t = i * dt;
				sim.Advance(motion, t, false, pivot, unit, dt);
				AssertEx.True(Vector3.Dot(unit, sim.Foot) >= -.00001f, "never penetrate the surface");
				peak = Math.Max(peak, Math.Abs(sim.Foot.X));
			}
			AssertEx.True(peak > .05f, "horizontal release momentum produces swing");
			AssertEx.Near(0f, Vector3.Dot(unit, sim.Foot), .001f, "settled at touchdown");
			var landed = sim.Foot;
			pivot.X += .32f;
			sim.Advance(motion, motion.Duration(false), false, pivot, unit, .41f);
			for (int i = 0; i < fps * 5; i++)
				sim.Advance(motion, motion.Duration(false), false, pivot, unit, dt);
			AssertEx.Equal(landed, sim.Foot, "stationary through hover drift and a long inventory frame");
			for (int i = 1; i <= (int)Math.Ceiling(motion.Duration(true) * fps); i++)
			{
				float t = i * dt;
				var previous = sim.Foot;
				sim.Advance(motion, t, true, pivot, unit, dt);
				if (t <= motion.LiftStart) AssertEx.Equal(landed, sim.Foot, "hold until straps are taut");
				AssertEx.True(Vector3.Distance(sim.Foot, previous) < 3.5f * dt, "continuous lift");
			}
			AssertEx.Near(CargoMotion.LockHeight, Vector3.Distance(sim.Foot, pivot), .002f, "winched up");
		}
	}

	[RegressionTest]
	private static void LoadTakesUpWireAndSlingsAfterBothCatchesLock()
	{
		foreach (var height in new[] { 4f, 7f, 17.2f, 46f })
		{
			var empty = new CargoMotion(height);
			var full = new CargoMotion(height, loaded: true);
			AssertEx.True(full.Duration(true) > empty.Duration(true), "loaded return has a longer pull");
			AssertEx.Equal(empty.Duration(false), full.Duration(false));
			AssertEx.True(full.Airborne(full.LiftStart + .25f, true) < empty.Airborne(empty.LiftStart + .25f, true),
				"a full box accelerates more gradually");
			foreach (var path in new[] { empty, full })
			{
				AssertEx.Near(1f, path.Slack(path.Duration(false), false), .0001f);
				AssertEx.Near(1f, path.WireSlack(path.Duration(false), false), .0001f);
				AssertEx.Near(0f, path.MotorPitch(path.Duration(false), false), .0001f);
				foreach (bool returning in new[] { false, true })
				{
					float knock = path.KnockAt(returning);
					float click = path.ClickAt(returning);
					AssertEx.True(knock < click && click < (returning ? path.LiftStart : path.Duration(false)), "latch cue follows contact");
					AssertEx.Near(0f, CargoMotion.Lid(path.Opening(knock, returning), returning), .0001f, "contact sound with lid shut");
					float catchAngle = CargoMotion.Latch(path.Opening(click, returning), left: true);
					AssertEx.True(catchAngle > -151f && catchAngle < 0f, "click while the catches move");
				}
				float lastLid = 112f;
				for (int step = 0; step <= 240; step++)
				{
					float t = step / 240f * path.LiftStart;
					float open = path.Opening(t, true);
					float lid = CargoMotion.Lid(open, true);
					AssertEx.True(lid <= lastLid + .0001f, "no reversed lid bounce on the way down");
					lastLid = lid;
					AssertEx.Near(0f, path.Airborne(t, true), .00001f);
					if (path.WireSlack(t, true) < 1f)
					{
						AssertEx.Near(0f, CargoMotion.Latch(open, true), .0001f);
						AssertEx.Near(0f, CargoMotion.Latch(open, false), .0001f);
					}
					AssertEx.True(path.WireSlack(t, true) <= path.Slack(t, true) + .0001f, "wire tightens first");
					if (open > 0f) AssertEx.Near(0f, path.MotorPitch(t, true), .0001f);
				}
				AssertEx.Near(0f, path.Slack(path.LiftStart, true), .0001f);
				AssertEx.Near(0f, path.MotorPitch(path.Duration(true), true), .0001f);
			}
		}
	}

	[RegressionTest]
	private static void GroundContactKeepsTheLowerCornersClearAsTheLoadTilts()
	{
		float w = CargoCradle.Width, d = CargoCradle.Depth;
		float radius = .5f * MathF.Sqrt(w * w + d * d);
		foreach (float angle in new[] { .04f, .25f, .35f, .66f, .88f })
		for (int i = 0; i <= 100; i++)
		{
			float height = i * .01f;
			float share = CargoMotion.TiltShare(height, MathF.Cos(angle), w, d);
			AssertEx.True(height + .0001f >= radius * MathF.Sin(angle * share), "no corner below the support plane");
		}
	}

	[RegressionTest]
	private static void CargoArrivalMirrorsTheCabinHandoffBeforePayout()
	{
		var motion = new CargoMotion(8.5f);
		float start = CargoMotion.ArrivalStart(true);
		var pivot = new Vector3(HoistPolicy.PulleyRight, HoistPolicy.PulleyUp, HoistPolicy.PulleyForward);
		Vector3 foot = pivot - Vector3.UnitY * CargoMotion.LockHeight;
		var inside = motion.HandoffAt(start, false);
		AssertEx.Equal(0f, inside.Slide);
		AssertEx.Equal(1f, inside.Gather);
		AssertEx.Equal(1f, inside.Recover);
		AssertEx.True(inside.CasePosition(foot).X + .587f < 1.09f, "starts behind the closed door");
		AssertEx.Near(0f, motion.HandoffAt(motion.SlingCue(false), false).Gather, .0001f);
		AssertEx.Equal(0f, motion.HandoffAt(CargoHandoff.ArrivalDoorClosed, false).Slide);
		foreach (int fps in new[] { 24, 60, 144 })
		{
			for (int frame = 0; ; ++frame)
			{
				float t = start + frame / (float)fps;
				if (t > CargoHandoff.ArrivalDoorClosed) break;
				var drop = motion.HandoffAt(t, false);
				var pickup = motion.HandoffAt(motion.Duration(true) - t, true);
				AssertEx.Near(pickup.Slide, drop.Slide, .00001f);
				AssertEx.Near(pickup.Gather, drop.Gather, .00001f);
				AssertEx.Near(pickup.Recover, drop.Recover, .00001f);
				AssertEx.Near(0f, Vector3.Distance(pickup.RailTip, drop.RailTip), .00001f);
				Vector3 p = drop.CasePosition(foot);
				AssertEx.Near(0f, Vector3.Distance(pickup.CasePosition(foot), p), .00001f);
				if (drop.Gather > 0f)
				{
					AssertEx.True(drop.RailTip.X >= p.X, "rails support the case until sling engages");
					AssertEx.Near(p.Y, drop.RailTip.Y, .0001f);
				}
				if (t <= 0f) AssertEx.Equal(1f, motion.Airborne(t, false));
				else AssertEx.Equal(0f, drop.Gather);
			}
		}
	}

	[RegressionTest]
	private static void CargoArrivalDoesNotConsumeTheSwingOrTheDepositWindow()
	{
		foreach (float height in new[] { 4f, 8.5f, 17.2f, 45f })
		{
			var motion = new CargoMotion(height);
			AssertEx.Equal(0f, CargoMotion.ArrivalStart(false));
			AssertEx.Equal(motion.Duration(true), motion.EndTime(true, false));
			AssertEx.Equal(motion.Duration(true) + CargoHandoff.End, motion.EndTime(true, true));
			AssertEx.Equal(motion.Duration(false), motion.EndTime(false, true));
			var start = CargoMotion.ArrivalStart(true);
			var pivot = Vector3.UnitY * height;
			var kick = Vector3.UnitX * .31f;
			var sim = new CargoSuspension(pivot, kick);
			for (float t = start; t < 0; t += .025f)
			{
				Vector3 moving = pivot + Vector3.UnitX * (.1f * t);
				sim.Advance(motion, t, false, moving, Vector3.UnitY, .025f);
				AssertEx.Near(0f, Vector3.Distance(sim.Foot, moving - Vector3.UnitY * CargoMotion.LockHeight), .0001f);
				AssertEx.Equal(0f, motion.Opening(t, false));
			}
			sim.Advance(motion, 0f, false, pivot, Vector3.UnitY, .025f);
			var direct = new CargoSuspension(pivot, kick);
			for (int i = 1; i <= Math.Ceiling(motion.EndTime(false, true) * 60f); i++)
			{
				float t = i / 60f;
				sim.Advance(motion, t, false, pivot, Vector3.UnitY, i == 1 ? .04f : 1f / 60);
				direct.Advance(motion, t, false, pivot, Vector3.UnitY, 1f / 60);
				AssertEx.Near(0f, Vector3.Distance(sim.Foot, direct.Foot), .0001f);
				if (motion.Opening(t, false) > 0f) AssertEx.Near(0f, sim.Foot.Y, .0001f);
			}
			AssertEx.Near(1f, motion.Opening(motion.EndTime(false, true), false), .0001f);
		}
	}

	[RegressionTest]
	private static void DoorStaysOpenUntilTheCarrierClearsTheRail()
	{
		Vector3 pivot = new(HoistPolicy.PulleyRight, HoistPolicy.PulleyUp, HoistPolicy.PulleyForward);
		foreach (float height in new[] { 4f, 8.5f, 17.2f, 45f })
		foreach (bool loaded in new[] { false, true })
		foreach (int fps in new[] { 24, 60, 144 })
		{
			var motion = new CargoMotion(height, loaded);
			float end = motion.Duration(true);
			Vector3 previous = default;
			for (int i = 0; i <= (int)Math.Ceiling((CargoHandoff.End + 1.5f) * fps); ++i)
			{
				float t = i / (float)fps - 1.5f;
				var handoff = new CargoHandoff(t);
				float line = CargoMotion.LockHeight + motion.Length * (1f - motion.Airborne(end + t, true));
				Vector3 p = handoff.CasePosition(pivot - line * Vector3.UnitY);
				if (i > 0) AssertEx.True(Vector3.Distance(p, previous) * fps < 3.5f, "continuous handoff");
				previous = p;
				// Include the skid, end plates and latches around the shell.
				if (p.X - .587f <= 1.365f && p.X + .587f >= 1.09f)
				{
					AssertEx.Near(CargoHandoff.DoorTravel, handoff.Slide, .0001f, "door fully aft");
					AssertEx.True(p.Y > .34f && p.Y + .852f < 1.76f, "clear the sill and roof");
					AssertEx.True(p.Z - .468f > 1.041f && p.Z + .452f < 2.44f, "clear the door posts");
				}
				if (p.X - .587f < 1.094f) AssertEx.True(p.Y > .85f, "lift over the seat edge");
				if (handoff.Gather > 0f)
				{
					AssertEx.Near(p.Y, handoff.RailTip.Y, .0001f, "supported after release");
					AssertEx.True(handoff.RailTip.X >= p.X, "rails under the centre before release");
					if (handoff.Recover > 0f) AssertEx.Near(.6f, handoff.RailTip.X - p.X, .0001f, "no sliding on the rails");
				}
				if (handoff.Recover > 0f) AssertEx.Equal(1f, handoff.Gather);
			}
		}
	}

	[RegressionTest]
	private static void HandoffEndsWithDoorShutAndEmptyRigOnTheAircraft()
	{
		var before = new CargoHandoff(-1.5f);
		Vector3 free = new(2.3f, -.7f, 1.3f);
		AssertEx.Equal(free, before.CasePosition(free));
		AssertEx.Equal(0f, before.Slide);
		var landed = new CargoHandoff(CargoHandoff.Release);
		AssertEx.Equal(0f, landed.Gather);
		AssertEx.Near(.42f, landed.CasePosition(free).Y, .0001f);
		foreach (float t in new[] { CargoHandoff.End, CargoHandoff.End + 2f })
		{
			var finish = new CargoHandoff(t);
			AssertEx.Equal(0f, finish.Slide);
			AssertEx.Equal(1f, finish.Recover);
			AssertEx.Near(HoistPolicy.PulleyRight, finish.ParkedBeam.X, .0001f);
			AssertEx.Near(HoistPolicy.PulleyForward, finish.ParkedBeam.Z, .0001f);
			AssertEx.True(finish.CasePosition(free).X + .587f < 1.09f, "inside even after a skipped frame");
		}
	}

	[RegressionTest]
	private static void FreezeAndSuddenDepartureDoNotLaunchTheCase()
	{
		Vector3 pulley = Vector3.UnitY * 8f;
		var sim = new CargoSuspension(pulley, Vector3.Zero);
		var before = sim.Foot;
		sim.Step(pulley, 8f, Vector3.Zero, Vector3.UnitY, 0);
		AssertEx.Equal(before, sim.Foot);
		pulley.X += .5f;
		sim.Step(pulley, CargoMotion.LockHeight, Vector3.Zero, Vector3.UnitY, .05f);
		AssertEx.True(sim.Foot.X < .35f, "case lags behind a moving helicopter");
		pulley.X += 90f;
		sim.Step(pulley, CargoMotion.LockHeight, Vector3.Zero, Vector3.UnitY, .4f);
		AssertEx.Near(0, sim.Foot.X - pulley.X, .001f, "animation cut rebases");
	}

	[RegressionTest]
	private static void GroundHoldAndDepartureJoinWithoutPopping()
	{
		var m = new CargoMotion(17.2f);
		AssertEx.Near(0f, m.Airborne(m.Duration(false) + 600f, false), .0001f);
		AssertEx.Near(1f, m.Opening(m.Duration(false) + 600f, false), .0001f);
		AssertEx.Near(1f, m.Opening(0f, true), .0001f);
		AssertEx.Near(0f, m.Airborne(CargoMotion.Door, true), .0001f);
		AssertEx.Near(1f, m.Airborne(m.Duration(true) + 120f, true), .0001f);
		AssertEx.Near(0f, m.Opening(m.Duration(true) + 120f, true), .0001f);
	}
}
