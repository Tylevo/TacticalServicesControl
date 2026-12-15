using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// A short visual cue, expressed relative to the body. The sender owns the
// clock. No item ids, inventory state or world coordinates cross the network.
internal readonly struct SlingCue
{
	internal readonly int Id;
	internal readonly byte Slot;
	internal readonly bool Quick;
	internal readonly float Seconds;
	internal SlingCue(int id, byte slot, bool quick, float seconds) =>
		(Id, Slot, Quick, Seconds) = (id, slot, quick, seconds);

	internal bool Active => Id > 0;
	internal bool Valid => Active && Slot is 1 or 2 && Seconds >= 0f && Seconds <= MaxLead;
	internal const float MaxLead = 2.25f;
	internal float Duration => Quick ? .375f : .575f;
	internal float Phase => Math.Clamp(Seconds / Duration, 0f, 1f);
	internal SlingCue Advance(float dt)
	{
		float time = Seconds + Math.Max(dt, 0);
		return Active && time <= MaxLead ? new SlingCue(Id, Slot, Quick, time) : default;
	}
}

// All timing and geometry are independent of EFT and Unity. This clip can
// also be driven by a timeline in a preview scene.
internal readonly struct SlingMotion
{
	internal readonly Vector3 Centre;
	internal readonly Quaternion Rotation;
	internal readonly float Phase;
	internal readonly float Slack;

	internal static float Ease(float t, float start, float end)
	{
		float u = Math.Clamp((t - start) / (end - start), 0f, 1f);
		return u * u * (3f - 2f * u);
	}

	internal SlingMotion(ExtractionStowFit fit, Vector3 held, Quaternion facing, float phase)
	{
		Phase = Math.Clamp(phase, 0f, 1f);
		float s = fit.Side;
		// Start by yielding downwards, carry the mass around the outside of
		// the torso and let the last centimetre settle as the webbing takes it.
		float across = Ease(Phase, .025f, .74f);
		float back = Ease(Phase, .235f, .925f);
		float seat = Ease(Phase, .62f, 1f);
		float drop = Ease(Phase, 0f, .49f);
		float extra = .016f * (Ease(Phase, .55f, .815f) - Ease(Phase, .815f, 1f));
		float side = s * Math.Max(Math.Abs(fit.Centre.X) + .115f, .346f);
		float x = held.X + (side - held.X) * across + (fit.Centre.X - side) * seat;
		float y = held.Y + (fit.Centre.Y - .048f - held.Y) * drop + .048f * seat - extra;
		float z = held.Z + (fit.Centre.Z - held.Z) * back;
		Centre = new Vector3(x, y, z);
		float turn = Ease(Phase, .055f, .835f);
		float roll = -.14f * s * (Ease(Phase, .09f, .52f) - Ease(Phase, .52f, .975f));
		Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll) *
			Quaternion.Slerp(facing, fit.Rotation, turn));
		Slack = .032f * (1f - Ease(Phase, .36f, .91f));
	}

	internal float Contact(bool guide) => 1f - (guide ? Ease(Phase, .585f, .885f) : Ease(Phase, .11f, .445f));

	internal Vector3 StrapPoint(ExtractionStowFit fit, int i)
	{
		Vector3 rest = fit.StrapPoint(i);
		if (i == 0 || i == 7)
			return Centre + Vector3.Transform(rest - fit.Centre, Rotation * Quaternion.Conjugate(fit.Rotation));
		if (i == 1 || i >= 5)
		{
			float share = i == 1 ? .37f : i == 5 ? .25f : .63f;
			rest += share * (Centre - fit.Centre) - Vector3.UnitY * Slack * share;
			rest.X = fit.Side * Math.Max(.125f, rest.X * fit.Side);
		}
		return rest;
	}
}
