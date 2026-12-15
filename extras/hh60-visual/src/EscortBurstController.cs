using System;

namespace TscHh60Visual
{
    // Burst timing for one gun. Escort is the patrol test timing. Suppression is
    // the TSC covered extraction: a longer settle on each new aim, longer
    // bursts at a higher rate, and a shorter pause between bursts.
    internal readonly struct EscortBurstProfile
    {
        internal static readonly EscortBurstProfile Escort = new EscortBurstProfile(
            EscortBurstController.SettleSeconds, EscortBurstController.RoundIntervalSeconds,
            EscortBurstController.CooldownSeconds, EscortBurstController.RoundsPerBurst);
        internal static readonly EscortBurstProfile Suppression = new EscortBurstProfile(0.8f, 0.1f, 2.0f, 6);

        internal readonly float Settle, Interval, Cooldown;
        // Rounds is the shortest burst; RoundsMax the longest (each burst draws
        // its length between them). CooldownJitter varies each pause by that share.
        internal readonly int Rounds, RoundsMax;
        internal readonly float CooldownJitter;

        internal EscortBurstProfile(float settle, float interval, float cooldown, int rounds)
            : this(settle, interval, cooldown, rounds, rounds, 0f) { }

        // The door gun settings' profile (DoorGunSettings.Profile).
        internal EscortBurstProfile(float settle, float interval, float cooldown, int rounds, int roundsMax, float cooldownJitter)
        {
            Settle = settle;
            Interval = interval;
            Cooldown = cooldown;
            Rounds = rounds;
            RoundsMax = roundsMax;
            CooldownJitter = cooldownJitter;
        }

        internal bool Valid => Positive(Settle, 10f) && Positive(Interval, 5f) && Positive(Cooldown, 60f) &&
            Rounds >= 1 && Rounds <= DoorGunFire.MaxBurstRounds && RoundsMax >= Rounds && RoundsMax <= DoorGunFire.MaxBurstRounds &&
            !float.IsNaN(CooldownJitter) && CooldownJitter >= 0f && CooldownJitter < 1f;

        private static bool Positive(float value, float maximum)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f && value <= maximum;
        }
    }

    // One instance belongs to one gun for one summoned aircraft. This requests
    // rounds only; the caller must repeat all live safety checks before firing.
    internal sealed class EscortBurstController
    {
        internal const float SettleSeconds = 0.6f;
        internal const float RoundIntervalSeconds = 0.12f;
        internal const float CooldownSeconds = 2.5f;
        internal const int RoundsPerBurst = 3;
        internal const int SessionRoundLimit = 60;
        internal const int MinRoundLimit = 1, MaxRoundLimit = 2000;

        private readonly EscortBurstProfile _profile;
        private readonly Random _random;
        private string _target, _pendingTarget, _fault;
        private float _lastTime, _targetSince, _nextRoundAt, _cooldownUntil, _lastProgress;
        private bool _hasTime, _settling;
        private int _burstAccepted, _burstLength;

        // Rounds this gun may fire for one summoned aircraft. The bench test keeps
        // the original 60; the escort setting can raise it for longer patrols.
        internal int RoundLimit { get; }
        internal int AcceptedRounds { get; private set; }
        internal int AimGeneration { get; private set; }
        internal string TargetId => _target;
        internal bool LimitReached => AcceptedRounds >= RoundLimit;

        internal EscortBurstController(int roundLimit = SessionRoundLimit)
            : this(roundLimit, EscortBurstProfile.Escort) { }

        internal EscortBurstController(int roundLimit, EscortBurstProfile profile, Random random = null)
        {
            if (!profile.Valid) throw new ArgumentOutOfRangeException(nameof(profile), "Unsupported burst timing.");
            RoundLimit = Math.Max(MinRoundLimit, Math.Min(MaxRoundLimit, roundLimit));
            _profile = profile;
            _random = random ?? new Random(Guid.NewGuid().GetHashCode());
            _burstLength = profile.Rounds;
        }

        // A round of this burst has been fired: later rounds may follow the walking aim.
        internal bool InBurst => _burstAccepted > 0;

        // The length this burst draws (between the profile's shortest and longest).
        internal int BurstLength => _burstLength;

        internal EscortBurstProfile Profile => _profile;
        internal string Status { get; private set; } = "Waiting for an eligible target";

        // A request must receive its matching RecordResult immediately, before
        // another Tick/Suspend. No accumulated interval produces catch-up fire.
        internal bool Tick(float now, string eligibleTargetId, out string expectedTargetId)
        {
            expectedTargetId = null;
            if (!ObserveTime(now)) return false;
            if (LimitReached)
            {
                Status = "Session round limit reached";
                return false;
            }
            if (string.IsNullOrWhiteSpace(eligibleTargetId))
            {
                ResetEligibility(now);
                Status = "Waiting for an eligible target";
                return false;
            }
            if (!string.Equals(_target, eligibleTargetId, StringComparison.Ordinal))
            {
                ResetEligibility(now);
                _target = eligibleTargetId;
            }
            if (_pendingTarget != null)
            {
                Status = "Waiting for the requested round result";
                return false;
            }
            if (now < _cooldownUntil)
            {
                Status = "Burst cooldown";
                return false;
            }
            if (!_settling)
            {
                if (AimGeneration == int.MaxValue)
                {
                    Fail("Disabled after aim generation overflow");
                    return false;
                }
                AimGeneration++;
                _targetSince = now;
                _settling = true;
                _burstLength = _profile.RoundsMax > _profile.Rounds
                    ? _profile.Rounds + _random.Next(_profile.RoundsMax - _profile.Rounds + 1)
                    : _profile.Rounds;
                // The caller observes the new generation and applies its aim
                // offset now, before the entire continuous settle period.
                Status = "Settling on a new burst aim";
                return false;
            }
            if (now - _targetSince < _profile.Settle)
            {
                Status = "Settling on the same eligible target";
                return false;
            }
            if (_burstAccepted == 0 && _lastProgress < _targetSince + _profile.Settle)
                _lastProgress = _targetSince + _profile.Settle;
            if (_burstAccepted > 0 && now < _nextRoundAt)
            {
                Status = "Spacing burst rounds";
                return false;
            }
            _pendingTarget = _target;
            expectedTargetId = _pendingTarget;
            Status = "Round requested; live safety check required";
            return true;
        }

        internal void RecordResult(float now, string expectedTargetId, bool accepted)
        {
            // The accepted count is never reduced by target loss, suspension or
            // a malformed result. Mismatched results disable further requests.
            bool pending = _pendingTarget != null;
            bool matches = pending && string.Equals(_pendingTarget, expectedTargetId, StringComparison.Ordinal);
            if (pending && accepted) AcceptedRounds++;
            if (!ObserveTime(now)) return;
            if (!matches)
            {
                Fail("Disabled after an unmatched round result");
                return;
            }
            _pendingTarget = null;
            if (!accepted)
            {
                _cooldownUntil = Math.Max(_cooldownUntil, now + _profile.Cooldown);
                ResetEligibility(now);
                Status = "Shot refused; burst aborted and cooling down";
                return;
            }
            _burstAccepted++;
            _lastProgress = now;
            if (LimitReached)
            {
                ResetEligibility(now);
                Status = "Session round limit reached";
            }
            else if (_burstAccepted >= _burstLength)
            {
                _burstAccepted = 0;
                _cooldownUntil = now + Pause();
                _settling = false;
                Status = "Burst cooldown";
            }
            else
            {
                // Schedule from the accepted attempt, not an overdue ideal
                // cadence: a delayed frame can never flush several old rounds.
                _nextRoundAt = now + _profile.Interval;
                Status = "Spacing burst rounds";
            }
        }

        // The requested round was not fired only because the barrel is still
        // following the aim, or the target is out of sight for a moment (no safety
        // refusal): the burst goes on and asks again.
        // If the barrel is not back within HoldLimitSeconds of the burst's last
        // progress (its settle or its last round), the burst ends as a refusal does.
        internal void RecordHold(float now, string expectedTargetId)
        {
            bool matches = _pendingTarget != null && string.Equals(_pendingTarget, expectedTargetId, StringComparison.Ordinal);
            if (!ObserveTime(now)) return;
            if (!matches)
            {
                Fail("Disabled after an unmatched round hold");
                return;
            }
            _pendingTarget = null;
            if (now - _lastProgress > DoorGunFire.HoldLimitSeconds)
            {
                _cooldownUntil = Math.Max(_cooldownUntil, now + Pause());
                ResetEligibility(now);
                Status = "Barrel did not come back on aim; burst ended";
                return;
            }
            Status = "Holding a round while the barrel follows the aim";
        }

        // The pause after a burst: the profile's, varied by its jitter.
        private float Pause()
        {
            if (!(_profile.CooldownJitter > 0f)) return _profile.Cooldown;
            double factor = 1.0 + (_random.NextDouble() * 2.0 - 1.0) * _profile.CooldownJitter;
            return (float)(_profile.Cooldown * factor);
        }

        // Used for disabled permission, UI/pause, unsafe flight, target loss,
        // and recall. Returning eligibility always needs a new settle period.
        internal void Suspend(float now)
        {
            if (!ObserveTime(now)) return;
            ResetEligibility(now);
            Status = LimitReached ? "Session round limit reached" : "Burst scheduling suspended";
        }

        private void ResetEligibility(float now)
        {
            if (_burstAccepted > 0 || _pendingTarget != null)
                _cooldownUntil = Math.Max(_cooldownUntil, now + _profile.Cooldown);
            _target = null;
            _pendingTarget = null;
            _burstAccepted = 0;
            _settling = false;
            _targetSince = now;
            _nextRoundAt = now;
        }

        private bool ObserveTime(float now)
        {
            if (_fault != null) { Status = _fault; return false; }
            if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f)
            {
                Fail("Disabled after invalid scaled time");
                return false;
            }
            if (_hasTime && now < _lastTime)
            {
                float remaining = Math.Max(0f, _cooldownUntil - _lastTime);
                if (_burstAccepted > 0 || _pendingTarget != null)
                    remaining = Math.Max(remaining, _profile.Cooldown);
                ResetEligibility(now);
                _cooldownUntil = now + remaining;
                _lastTime = now;
                Status = "Scaled clock reset; fresh target settling required";
                return false;
            }
            _hasTime = true;
            _lastTime = now;
            return true;
        }

        private void Fail(string reason)
        {
            _fault = reason;
            _target = null;
            _pendingTarget = null;
            _burstAccepted = 0;
            _settling = false;
            Status = reason;
        }
    }
}
