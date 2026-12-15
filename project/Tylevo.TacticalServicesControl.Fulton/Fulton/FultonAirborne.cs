using System;
using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Integration;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// All distances are relative to the same sampled caller, never a second network clock.
internal static class FultonAirborne
{
	internal static float Smooth(float x)
	{
		x = Math.Clamp(x, 0f, 1f);
		return x * x * (3f - 2f * x);
	}

	internal static float TakeUp(float tau) => Smooth(tau / .68f);

	// The rope can move before its rider. Never use the caller's catch
	// clock to pull a later rider sideways while their feet are planted.
	internal static float LiftBlend(float elapsed, float lift) => Smooth((elapsed - lift) / .62f);
	internal static float LiftBlend(FultonTeam team, int slot) =>
		LiftBlend(slot < 0 ? team.Tau : RiderTime(team, slot), team.Lift);

	internal const float Interval = .55f;
	internal const float Gap = 6.5f;

	// The host freezes the occupied slots at brace. An empty bay never adds a pause.
	internal static int Order(FultonTeam team, int slot)
	{
		int order = 0;
		for (int i = 0; i <= slot; i++) if (team.State[i] == FultonSeat.Riding) order++;
		return order;
	}

	internal static float RiderTime(FultonTeam team, int slot) =>
		Math.Max(0, team.Tau - Interval * Order(team, slot));

	internal static Vector3 Offset(FultonTeam team, int slot) =>
		slot < 0 ? Vector3.Zero : team.Passengers[slot].Offset;

	internal static void Place(FultonTeam team, FultonFlightPlan plan, FultonAirframe airframe)
	{
		var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, team.Heading * MathF.PI / 180f);
		var lead = FultonRidePath.HarnessAt(plan, airframe, team.Tau);
		for (int i = 0; i < FultonTeam.Spares; i++)
		{
			if (team.State[i] != FultonSeat.Riding) continue;
			int order = Order(team, i);
			float clock = RiderTime(team, i);
			float flight = Math.Max(0, clock - team.Lift);
			var behind = FultonRidePath.HarnessAt(plan, airframe, clock) - lead;

			// Follow the actual past trajectory until this rider is clear. At reel-in speed
			// a constant time lag alone stretches a single lead beyond 50 metres.
			float distance = behind.Length();
			float limit = Gap * order;
			float takeUp = flight * (2.9f + .18f * order);
			float reel = 1f - (1f + takeUp) * MathF.Exp(-takeUp);
			if (distance > 1e-4f)
			{
				// Ease into the length limit over the final third to avoid a velocity step.
				float excess = Math.Max(0, distance - .67f * limit);
				float allowance = .33f * limit;
				float shortening = excess - allowance * (1f - MathF.Exp(-excess / allowance));
				behind *= 1f - reel * shortening / distance;
			}

			float free = Smooth(flight / 1.1f);
			float phase = flight * (2.35f + .15f * i) + 2.1f * i;
			float swing = .13f * MathF.Sin(phase) + .19f * MathF.Sin(flight * 4.2f) * MathF.Exp(-flight * .85f);
			float lane = i == 0 ? -1.42f : i == 1 ? 1.42f : 0f;
			behind.X += lane * (1f - .67f * free) + swing * free;
			behind.Y += free * (-.35f * order + .08f * MathF.Sin(phase * .85f));
			behind.Z -= (i == 2 ? 1.48f : .30f) * (1f - free);
			var sample = plan.Evaluate(Math.Min(clock, plan.Tuning.TowSeconds));
			bool winch = clock >= plan.Tuning.TowSeconds;
			float speed = winch ? FultonFlightPlanner.AircraftVelocity(plan.Tuning, clock).Length() : sample.HarnessVelocity.Length();
			float load = winch ? .15f : Math.Clamp(sample.LiftAcceleration / plan.Tuning.MaxLiftAcceleration, 0f, 1f);
			team.Passengers[i] = new FultonPassenger(Vector3.Transform(behind, yaw), speed, load);
		}
	}

	// A guest can have different local flight settings. Preserve the host's taut line, lift
	// and hand-off instants when sampling the local precomputed pose.
	internal static float PoseTime(FultonTeam team, int slot, FultonDanglePlan plan)
	{
		float tau = RiderTime(team, slot);
		float tow = team.Duration - FultonWinch.Seconds;
		if (tau >= tow) return plan.TowSeconds + (tau - tow);
		if (tau < team.Taut) return plan.TautTime * tau / team.Taut;
		if (tau < team.Lift) return plan.TautTime + (plan.LiftOffTime - plan.TautTime) * (tau - team.Taut) / (team.Lift - team.Taut);
		return plan.LiftOffTime + (plan.TowSeconds - plan.LiftOffTime) * (tau - team.Lift) / (tow - team.Lift);
	}

	internal static void Pressure(float age, float speed, float load, out float dark, out float wind)
	{
		float rush = Smooth((speed - 3f) / 46f);
		float pulse = age < 0 ? 0 : Smooth(age / .095f) * MathF.Exp(-Math.Max(0f, age - .095f) / .47f);
		float force = Math.Clamp(load, 0f, 1f);
		float pressure = Math.Max(rush, force * .89f);
		dark = Math.Min(.94f, .72f * pressure + .78f * pulse * (1f - .72f * pressure));
		wind = Math.Max(.88f * rush, .68f * pulse + .18f * force);
	}
}
