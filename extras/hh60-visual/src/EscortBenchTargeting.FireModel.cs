using System;
using UnityEngine;

namespace TscHh60Visual
{
    // The door gun's fire model on the scheduled guns (DoorGunFire): the first
    // round of a burst needs the strict aim (EscortBenchSafetyPolicy.Aligned);
    // later rounds may leave while the gunner walks the fire within
    // DoorGunFire.BurstAimTolerance; and every round leaves inside the spread
    // cone. The safety checks (muzzle, hull, rotors, protected players, a visible
    // target) always trace the round's real direction, after the spread.
    internal sealed partial class EscortBenchTargeting
    {
        private float _spreadDegrees;
        private readonly System.Random _spreadRandom = new System.Random(Guid.NewGuid().GetHashCode());

        // Set by the burst owner before each scheduled round: true once the burst has fired a round.
        internal bool InBurst { get; set; }

        // Whether the last refusal was only the barrel still following the aim: the burst may hold, not end.
        internal bool LastRefusalWasTracking { get; private set; }

        // The spread cone's radius, degrees (the "Door guns / Spread" setting).
        internal void SetSpread(float spreadDegrees)
        {
            _spreadDegrees = EscortBenchSafetyPolicy.Finite(spreadDegrees) ? Mathf.Clamp(spreadDegrees, 0f, DoorGunFire.MaxSpread) : 0f;
        }

        private bool AimedEnough(float errorDegrees)
        {
            if (!InBurst) return EscortBenchSafetyPolicy.Aligned(errorDegrees);
            return EscortBenchSafetyPolicy.Finite(errorDegrees) && errorDegrees >= 0f && errorDegrees <= DoorGunFire.BurstAimTolerance;
        }

        private bool TrackingRefusal(string why, out string reason)
        {
            LastRefusalWasTracking = true;
            return Reject(why, out reason);
        }

        // This round's direction inside the spread cone round the barrel.
        private Vector3 SpreadDirection(Vector3 barrel)
        {
            if (!(_spreadDegrees > 0f)) return barrel;
            var d = DoorGunFire.Disperse(new GunVector(barrel.x, barrel.y, barrel.z), _spreadDegrees,
                _spreadRandom.NextDouble(), _spreadRandom.NextDouble());
            var shot = new Vector3(d.X, d.Y, d.Z);
            return Finite(shot) && shot.sqrMagnitude > 0.5f ? shot.normalized : barrel;
        }
    }
}
