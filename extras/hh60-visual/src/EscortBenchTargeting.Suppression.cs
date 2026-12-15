using System;
using EFT.InventoryLogic;
using UnityEngine;

namespace TscHh60Visual
{
    // Door gun fire for the TSC covered extraction. The gun tracks a visible,
    // confirmed hostile AI and aims at an offset from its chest point: a walking
    // aim that moves from near the target onto it during each burst
    // (SetWalkAim), or a near-miss aim that never covers the body
    // (SetSuppressionAim). A round may land on the ground, on a wall, on the
    // target or on another hostile near the target. The own hull, the rotors and every
    // protected person stay checked along the whole native path, as for the
    // held-trigger shots. Only the independent guns (left 0, right 1) use this.
    internal sealed partial class EscortBenchTargeting
    {
        private bool _suppressionAim;
        private SuppressionOffset _suppressionOffset;

        internal bool SetSuppressionAim(string targetId, SuppressionOffset offset, out string reason)
        {
            reason = null;
            if (_disposed || _fixedGunIndex < 0 || !_movingMode || string.IsNullOrEmpty(targetId) ||
                _target == null || !string.Equals(targetId, EligibleTargetId, StringComparison.Ordinal) ||
                !string.Equals(targetId, _target.ProfileId, StringComparison.Ordinal))
            { reason = "suppression target is no longer eligible"; return false; }
            if (!SuppressionAim.Allowed(offset))
            { reason = "suppression aim must be finite, within " + SuppressionAim.MaximumOffset + "m and outside the body"; return false; }
            _burstTargetId = targetId;
            _burstOffset = Vector3.zero;
            _suppressionAim = true;
            _suppressionOffset = offset;
            return true;
        }

        // The walking aim of this moment (SuppressionAim.Walk). Set again every
        // frame while the burst walks; it may cover the body. Every safety check
        // still traces each round's real path.
        internal bool SetWalkAim(string targetId, SuppressionOffset offset, out string reason)
        {
            reason = null;
            if (_disposed || _fixedGunIndex < 0 || !_movingMode || string.IsNullOrEmpty(targetId) ||
                _target == null || !string.Equals(targetId, EligibleTargetId, StringComparison.Ordinal) ||
                !string.Equals(targetId, _target.ProfileId, StringComparison.Ordinal))
            { reason = "walking aim target is no longer eligible"; return false; }
            if (!SuppressionAim.WalkAllowed(offset))
            { reason = "walking aim must be finite and within " + SuppressionAim.MaximumOffset + "m"; return false; }
            _burstTargetId = targetId;
            _burstOffset = Vector3.zero;
            _suppressionAim = true;
            _suppressionOffset = offset;
            return true;
        }

        // The offset in world space, from the sight line of this gun to the
        // chest point now (zero when a walking aim is on the chest point).
        private Vector3 SuppressionWorldOffset(Vector3 torso)
        {
            var gun = _guns[_selected];
            Vector3 forward = gun != null && gun.Available ? torso - gun.Muzzle : Vector3.forward;
            forward = Finite(forward) && forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // A sight line within 30 degrees of vertical uses another reference axis.
            if (right.sqrMagnitude < 0.25f) right = Vector3.Cross(Vector3.forward, forward);
            right.Normalize();
            Vector3 up = Vector3.Cross(forward, right).normalized;
            return right * _suppressionOffset.Side + up * _suppressionOffset.Up;
        }

        internal bool TryGetSuppressionShot(string requiredTargetId, out Vector3 origin, out Vector3 direction,
            out Ammo expectedAmmo, out string reason)
        {
            origin = direction = Vector3.zero;
            expectedAmmo = null;
            reason = null;
            LastRefusalWasTracking = false;
            try
            {
                if (_disposed || !Ready(out reason)) return Reject(reason ?? "bench disposed", out reason);
                if (_fixedGunIndex < 0 || !_movingMode || _ballistics == null || _aim == null)
                    return Reject("suppression needs an independent moving gun", out reason);
                if (_target == null) return Reject(_scanReason, out reason);
                if (string.IsNullOrEmpty(requiredTargetId) ||
                    !string.Equals(requiredTargetId, _target.ProfileId, StringComparison.Ordinal))
                    return Reject("settled burst target changed; a new settle is required", out reason);
                // Without a walking or near-miss aim set for this target: no round.
                if (!_suppressionAim || !string.Equals(_burstTargetId, _target.ProfileId, StringComparison.Ordinal))
                    return Reject("no suppression aim for this target", out reason);
                var players = _world.AllAlivePlayersList;
                if (players == null || players.Count > MaximumPlayers || !players.Contains(_target))
                    return Reject("live player registry changed or exceeds bench limit", out reason);
                if (!ConfirmedHostile(_target)) return Reject("target is no longer a confirmed hostile AI", out reason);
                Vector3 torso;
                if (!TryTorso(_target, out torso)) return Reject("target torso unavailable", out reason);
                var gun = _guns[_selected];
                if (!UpdateMotion(out reason, true)) return Reject(reason, out reason);
                Ammo ammo;
                EscortAimSolution desired;
                if (!SolveMovingAim(gun, torso, out ammo, out desired, out reason)) return Reject(reason, out reason);
                Vector3 muzzle = gun.Muzzle, barrel = gun.Barrel;
                if (!Finite(muzzle) || !Finite(barrel) || barrel.sqrMagnitude < 0.999f || barrel.sqrMagnitude > 1.001f)
                    return Reject("current barrel geometry is invalid", out reason);
                float yaw, pitch, distance;
                if (!AimGeometry(gun, torso, out yaw, out pitch, out distance, out reason)) return Reject(reason, out reason);
                gun.Angles(desired.Direction, out yaw, out pitch);
                if (!EscortBenchSafetyPolicy.WithinLimits(distance, yaw, pitch, out reason))
                    return Reject("predicted aim " + reason, out reason);
                gun.Angles(barrel, out yaw, out pitch);
                if (!EscortBenchSafetyPolicy.WithinLimits(distance, yaw, pitch, out reason))
                    return Reject("actual barrel " + reason, out reason);
                if (!AimedEnough(Vector3.Angle(barrel, desired.Direction)))
                    return TrackingRefusal("tracking; barrel has not reached the suppression aim", out reason);
                // The round leaves inside the spread cone; every check below traces that real direction.
                Vector3 shot = SpreadDirection(barrel);
                gun.Angles(shot, out yaw, out pitch);
                if (!EscortBenchSafetyPolicy.WithinLimits(distance, yaw, pitch, out reason))
                    return TrackingRefusal("spread round " + reason, out reason);
                EscortAimSolution path;
                if (!_aim.TryTrace(ammo, muzzle, shot, EscortBenchSafetyPolicy.MaximumDistance, out path, out reason))
                    return Reject("suppression native path: " + reason, out reason);
                Physics.SyncTransforms();
                if (!MuzzleClear(gun, muzzle, shot, out reason)) return Reject(reason, out reason);
                // The gunner fires only at or near a hostile that it can see now. A target
                // out of sight holds the round: the burst ends if it stays hidden (DoorGunFire.HoldLimitSeconds).
                if (!TargetIsFirstHit(muzzle, (torso - muzzle).normalized, distance + 1.5f, _target, out reason))
                    return TrackingRefusal("target out of sight: " + reason, out reason);
                if (!FreeFlightHullClear(path, out reason)) return Reject(reason, out reason);
                if (!FreeProtectedPlayersClear(path, muzzle, shot, ammo, out reason)) return Reject(reason, out reason);
                origin = muzzle;
                direction = shot;
                expectedAmmo = ammo;
                AimPoint = desired.PredictedTarget;
                SetSummary("READY suppression near " + ShortId(_target.ProfileId) + " " + distance.ToString("F0") + "m");
                return true;
            }
            catch (Exception error)
            {
                _queryFailed = true;
                origin = direction = Vector3.zero;
                expectedAmmo = null;
                Hh60Controller.Log?.LogWarning("[CoveredExtraction] Suppression shot blocked by unsupported query: " + error);
                return Reject("unsupported suppression query: " + error.GetType().Name, out reason);
            }
        }
    }
}
