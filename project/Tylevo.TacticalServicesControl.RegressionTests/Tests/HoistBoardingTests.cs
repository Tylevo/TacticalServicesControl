using System.Numerics;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SamSWAT.FireSupport.ArysReloaded.Fika;

internal static class HoistBoardingTests
{
	[RegressionTest]
	private static void HoistRiderClearsTheDoorBeforeTheExtractionCall()
	{
		var hook = new Vector3(2.35f, 1.5f, 1.1f);
		foreach (var start in new[] { new Vector3(2.35f, .03f, 1.1f), new Vector3(2.16f, -.11f, .89f), new Vector3(2.54f, .22f, 1.45f) })
		foreach (int fps in new[] { 24, 60, 144 })
		{
			var last = start;
			for (int i = -2 * fps; i < 3 * fps; ++i)
			{
				float t = i / (float)fps;
				var b = new HoistBoarding(t);
				Vector3 p = b.Feet(start);
				AssertEx.True(Vector3.Distance(last, p) * fps < 3.5f, "smooth pull");
				AssertEx.True(b.Slide >= 0f && b.Slide <= HoistBoarding.Travel);
				if (p.X < 1.6f && p.X > .69f)
				{
					AssertEx.Near(HoistBoarding.Travel, b.Slide, .0001f, "clear rail");
					AssertEx.Near(1f, b.Crouch, .001f, "already crouched");
					AssertEx.True(p.Y > .339f && p.Z > 1.35f && p.Z < 1.6f, "through the doorway");
				}
				if (b.Reel > 0f) AssertEx.Equal(1f, b.Release);
				if (b.Finished)
				{
					AssertEx.Equal(0f, b.Slide);
					AssertEx.Near(0f, Vector3.Distance(HoistBoarding.Inside, p), .0001f);
					AssertEx.Near(0f, Vector3.Distance(HoistBoarding.Parked, b.Hook(hook)), .0001f);
				}
				last = p;
			}
		}
		AssertEx.False(new HoistBoarding(HoistBoarding.Shut).Finished);
		AssertEx.True(new HoistBoarding(HoistBoarding.Duration).Finished);
		float max = HoistPolicy.LowerSeconds(HoistPolicy.MaxCable) + HoistPolicy.TakeUpSeconds +
			HoistClipOn.MaxSeconds + HoistPolicy.LiftSeconds(HoistPolicy.MaxCable, 1000f) +
			HoistBoarding.Duration + HoistPolicy.AboardTimeoutSeconds;
		AssertEx.True(max < HoistPolicy.MaxDepartureHoldSeconds, "include boarding in the maximum hover");
	}

	private static HoistRideCue Send(HoistPhase phase, float value = 0f, string id = "flight", string rider = "pmc")
	{
		var outbound = new HoistRidePacket { Cue = new HoistRideCue(id, rider, phase, value, true) };
		var writer = new NetDataWriter();
		outbound.Serialize(writer);
		var reader = new NetDataReader(writer.CopyData());
		var inbound = new HoistRidePacket();
		inbound.Deserialize(reader);
		AssertEx.Equal(0, reader.AvailableBytes);
		AssertEx.Equal(phase, inbound.Cue.Phase);
		AssertEx.True(inbound.Cue.Cabin);
		return inbound.Cue;
	}

	[RegressionTest]
	private static void ObserverHoldsOnlyTheMatchingFlightThroughBoarding()
	{
		var view = new HoistWatch("flight");
		view.Apply(Send(HoistPhase.Lowering, 8f, "other"));
		AssertEx.False(view.Holds);
		view.Apply(Send(HoistPhase.Lowering, 8f));
		AssertEx.True(view.Holds);
		AssertEx.Equal(8f, view.Depth);
		view.Apply(Send(HoistPhase.Ready));
		AssertEx.False(view.Holds);
		view.Apply(Send(HoistPhase.TakingUp, rider: "different"));
		AssertEx.False(view.Holds);
		view.Apply(Send(HoistPhase.TakingUp));
		AssertEx.True(view.Holds);
		view.Apply(Send(HoistPhase.Ready));
		AssertEx.False(view.Holds, "cancel before clip");
		view.Apply(Send(HoistPhase.TakingUp));
		view.Apply(Send(HoistPhase.Lifting, 6.5f));
		view.Advance(6.5f);
		view.Apply(Send(HoistPhase.Lifting, 4f));
		AssertEx.Equal(0f, view.AtTop, "duplicate does not rewind");
		view.Advance(HoistBoarding.Duration);
		AssertEx.True(view.Holds);
		AssertEx.False(view.Complete);
		view.Apply(Send(HoistPhase.Aboard));
		view.Apply(Send(HoistPhase.Closed));
		AssertEx.True(view.Complete);
		AssertEx.False(view.Holds);
	}

	[RegressionTest]
	private static void LostAndInvalidRideCuesCannotHoldTheObserverIndefinitely()
	{
		foreach (float invalid in new[] { float.PositiveInfinity, float.NaN, -1f, 300f })
			AssertEx.False(Send(HoistPhase.Lifting, invalid).Valid);
		AssertEx.False(Send((HoistPhase)100).Valid);
		AssertEx.False(Send(HoistPhase.Ready, id: "").Valid);
		var watch = new HoistWatch("flight");
		watch.Apply(Send(HoistPhase.TakingUp));
		watch.Apply(Send(HoistPhase.Lifting, 8f));
		watch.Advance(15f);
		AssertEx.True(watch.TimedOut);
		AssertEx.False(watch.Holds);
		AssertEx.False(watch.Complete);
		var cancelled = new HoistWatch("flight");
		cancelled.Apply(Send(HoistPhase.Lifting, 6f));
		cancelled.Apply(Send(HoistPhase.Closed));
		cancelled.Apply(Send(HoistPhase.Aboard));
		AssertEx.False(cancelled.Holds);
		AssertEx.False(cancelled.Complete);
	}
}
