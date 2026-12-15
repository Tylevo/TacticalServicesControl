using SamSWAT.FireSupport.ArysReloaded.Unity;
using UnityEngine;

internal static class JetReturnTests
{
	[RegressionTest]
	private static void OnlyTheMatchingReturnCanReuseAJet()
	{
		AssertEx.True(JetReturnPath.Matches("request:pass:0", "request:pass:1"));
		AssertEx.False(JetReturnPath.Matches("request:pass:0", "another:pass:1"));
		AssertEx.False(JetReturnPath.Matches("request:pass:0", "request:pass:0"));
		AssertEx.False(JetReturnPath.Matches("request:pass:1", "request:pass:1"));
		AssertEx.False(JetReturnPath.Matches("", ""));
		AssertEx.False(JetReturnPath.Matches(":pass:0", ":pass:1"));
		AssertEx.Near(35f, JetReturnPath.Spacing(14f), .001f, "legacy config");
		AssertEx.Near(35f, JetReturnPath.Spacing(float.NaN), .001f, "missing config");
		AssertEx.Near(42f, JetReturnPath.Spacing(42f), .001f, "longer delay");
	}

	[RegressionTest]
	private static void RolloutIsContinuousAtDifferentFrameRatesAndNetworkDelays()
	{
		foreach (float gap in new[] { 35f, 39f, 45f })
		foreach (float late in new[] { -.25f, 0f, .157f, .5f, 1.25f })
		foreach (int fps in new[] { 24, 60, 144 })
		foreach (var d in new[] { Vector3.forward, Vector3.right, new Vector3(.53f, 0, -.85f).normalized })
		{
			var scene = new Vector3(93f, -7f, -110f);
			var forward = A10ShotPlanner.GetAircraftForward(d);
			var entry = scene + forward * 170f + Vector3.up * A10ShotPlanner.AircraftAltitude;
			var ret = JetReturnPath.ReturnDirection(d);
			AssertEx.Near(.573576f, Vector3.Dot(forward, ret), .0001f, "55 degree offset");
			float turn = gap - JetReturnPath.OutboundSeconds;
			var path = new JetReturnPath(entry, forward, 180f, scene, ret, turn);
			float ack = turn + late;
			path.Sample(ack, out var before, out var face, out float tilt);
			path.Confirm(ack);
			path.Sample(ack, out var after, out var heading, out float roll);
			AssertEx.Near(0f, Vector3.Distance(before, after), .001f, "no jump at handoff");
			AssertEx.Near(1f, Vector3.Dot(face, heading), .0001f, "no yaw snap");
			AssertEx.Near(tilt, roll, .001f, "no roll snap");
			AssertEx.False(path.Sample(0f, out var p, out var h, out float bank));
			AssertEx.Near(0f, Vector3.Distance(entry, p), .001f, "entry");
			AssertEx.Near(1f, Vector3.Dot(forward, h), .0001f, "entry heading");
			float maxBank = 0f, maxClimb = 0f;
			for (int frame = 1; frame < (ack + 8f) * fps; frame++)
			{
				path.Sample((float)frame / fps, out var next, out var nextHeading, out float nextBank);
				float speed = Vector3.Distance(next, p) * fps;
				AssertEx.True(speed > 85f && speed < 230f, $"frame speed {speed} at {frame} / {fps}, gap {gap}, delta {late}");
				AssertEx.True(Vector3.Dot(h, nextHeading) > .998f);
				AssertEx.True(Math.Abs(nextBank - bank) * fps < 28f);
				maxBank = Math.Max(maxBank, Math.Abs(nextBank));
				maxClimb = Math.Max(maxClimb, next.y - entry.y);
				p = next; h = nextHeading; bank = nextBank;
			}
			AssertEx.True(maxBank > 45f && maxClimb > 100f);
			AssertEx.True(path.Sample(ack + 8f, out p, out h, out bank));
			AssertEx.Near(0f, Vector3.Distance(p, A10ShotPlanner.GetAircraftPositionAtFire(scene, ret)), .005f, "matches second pass");
			AssertEx.Near(1f, Vector3.Dot(h, -ret), .0001f, "return heading");
			AssertEx.Near(0f, bank, .0001f, "level on return");
		}
	}

	[RegressionTest]
	private static void FlightStreaksMoveOnTheLocalClockAndEndAtTheHostCue()
	{
		var forward = Vector3.right;
		var reference = new Vector3(1200f, 320f, 180f);
		var end = new Vector3(50f, 1f, 6f);
		// Packet chunks arriving out of order must not reset the animation clock.
		foreach (int index in new[] { 40, 49, 0, 20, 19, 39 })
		{
			float offset = index * .04f;
			var from = reference + forward * (A10ShotPlanner.StrafeSpeed * offset);
			var segment = new A10TracerSegment(from, forward, end + Vector3.up, end, offset + 1.1f);
			AssertEx.True(JetTrailMotion.TryWindow(segment, reference, forward, out float start, out float stop));
			AssertEx.Near(offset, start, .001f, "per-streak clock");
			AssertEx.Near(segment.ImpactDelaySeconds, stop, .0001f, "preserve cue");
			AssertEx.False(JetTrailMotion.Sample(from, end, -.01f, out _, out _));
			AssertEx.True(JetTrailMotion.Sample(from, end, 0f, out var tail, out var head));
			AssertEx.Near(0f, Vector3.Distance(tail, from), .001f, "attached start");
			float last = Vector3.Distance(from, end);
			for (int i = 1; i < 90; i++)
			{
				AssertEx.True(JetTrailMotion.Sample(from, end, i / 90f, out tail, out head));
				AssertEx.True(Vector3.Distance(head, end) < last && Vector3.Distance(head, tail) < 102f);
				AssertEx.True(Vector3.Distance(head, end) < Vector3.Distance(tail, end));
				last = Vector3.Distance(head, end);
			}
			AssertEx.False(JetTrailMotion.Sample(from, end, 1f, out _, out _));
			AssertEx.False(JetTrailMotion.Sample(from, end, 1.2f, out _, out _));
			segment.IsValid = false;
			AssertEx.False(JetTrailMotion.TryWindow(segment, reference, forward, out _, out _));
		}
	}
}
