using System;
using System.Collections;
using System.Threading;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using UnityEngine;

namespace TscHh60Visual
{
    public sealed partial class Hh60Controller
    {
        private Component _coverAircraft;
        private GameObject _coverPoint;
        private Transform _coverMain;
        private CancellationToken _coverCancellation;
        private float _coverInboundHullSpeed;
        private GameWorld _coverWorld;
        private Player _coverCaller;
        private HelicopterModel _coverModel;
        private ExtractionGunVisuals _coverGuns;
        private EscortBenchTargeting _coverTargeting;
        private EscortBenchBallistics _coverBallistics;
        private EscortBenchAircraft _coverPresentation;
        private Coroutine _coverEffectsLoad;
        private IEnumerator _coverEffectsIterator;
        private int _coverGeneration;
        private bool _coverFailed, _coverHasRequest, _coverArrived;
        private string _coverMessage;

        // Covered extraction: one targeting, burst controller and burst center
        // per door gun (0 left, 1 right). Rounds count for the whole pickup.
        private bool _dedicatedPickup;
        private EscortBenchTargeting _coverRightTargeting;
        private readonly EscortBurstController[] _coverBursts = new EscortBurstController[2];
        private readonly int[] _coverAimGeneration = new int[2];
        private readonly SuppressionOffset[] _coverBurstCenter = new SuppressionOffset[2];
        // Walking fire: each burst's start and end aim, and the time of its first round.
        private readonly SuppressionOffset[] _coverWalkFrom = new SuppressionOffset[2], _coverWalkTo = new SuppressionOffset[2];
        private readonly float[] _coverFirstRoundAt = new float[2];
        private DoorGunSettings _coverDoorGun = DoorGunSettings.Default;
        private readonly int[] _coverRoundsFired = new int[2];
        private System.Random _coverAimRandom;
        private float _coverNextReport;

        private bool CoverWindowActive => _coverHasRequest &&
            (!_coverArrived || (_coverPoint != null && _coverPoint.activeInHierarchy)) &&
            _coverAircraft != null && _coverAircraft.gameObject.activeInHierarchy && _coverMain != null &&
            !_coverCancellation.IsCancellationRequested;
        private const int CoveredRoundsPerGun = 600;

        internal static void BeginRequest(Component aircraft, bool covered, bool localPoint, bool visualOnly,
            CancellationToken cancellation, float speed, string requestId)
        {
            if (_host == null || aircraft == null) return;
            try
            {
                if (_host._coverAircraft == aircraft) _host.ShutdownExtractionCover();
                // Fika marks even the approved caller's flight as visual-only.
                bool dedicated = covered && visualOnly && IsPickupPeer(false);
                _host.SetCoveredLook(aircraft, covered && (!visualOnly || dedicated));
                if (!localPoint || !covered || (visualOnly && !dedicated)) return;
                if (dedicated && !DedicatedPickupAvailable(false, out _)) return;
                if (cancellation.IsCancellationRequested) return;
                if (!EscortBenchSafetyPolicy.Finite(speed) || speed < .5f || speed > 3f)
                    throw new InvalidOperationException("Unsupported native helicopter speed multiplier.");
                _host.ShutdownExtractionCover();
                _host._coverAircraft = aircraft;
                _host._coverMain = FindDescendant(aircraft.transform, "b_vhc_main");
                _host._coverCancellation = cancellation;
                // Installed clip derivative bounds over every key/20ms interval
                // give <74m/s for the complete 11m physical hull/rotor radius.
                // Round up and scale by native animation speed (0.5-3), while
                // retaining the existing 70m/s minimum used by escort flight.
                _host._coverInboundHullSpeed = Mathf.Max(70f, 80f * speed);
                _host._coverHasRequest = true;
                _host._dedicatedPickup = dedicated;
                if (dedicated) EscortBridge.Roster.Start(requestId);
                Log.LogInfo("[CoveredExtraction] Covered extraction inbound; the door gunners cover the approach and the pickup.");
            }
            catch (Exception error)
            {
                _host.ShutdownExtractionCover();
                Log.LogError("[ExtractionCover] Optional inbound gun setup failed: " + error);
            }
        }

        // The HH-60 look for one request of the pooled native aircraft.
        private void SetCoveredLook(Component aircraft, bool covered)
        {
            try
            {
                var visual = aircraft.GetComponent<VisualInstance>();
                if (visual != null) visual.SetRequestPin(covered);
            }
            catch (Exception error)
            {
                Log.LogWarning("[CoveredExtraction] HH-60 look unavailable for this request: " + error.GetBaseException().Message);
            }
        }

        internal static void Arrive(Component aircraft, GameObject point, CancellationToken cancellationToken)
        {
            if (_host == null || point == null) return;
            try
            {
                // Keep the same guns, effects and cadence through arrival. Old
                // coroutine callbacks must not promote a newer pooled request.
                if (!_host._coverHasRequest || _host._coverAircraft != aircraft ||
                    _host._coverCancellation != cancellationToken) return;
                _host._coverPoint = point;
                _host._coverArrived = true;
                _host._coverTargeting?.SetHullMotionSpeed(70f);
                _host._coverRightTargeting?.SetHullMotionSpeed(70f);
            }
            catch (Exception error)
            {
                _host.ShutdownExtractionCover();
                Log.LogError("[ExtractionCover] Optional pickup gun transition failed: " + error);
            }
        }

        internal static void Cancel(Component aircraft)
        {
            try
            {
                if (_host != null && _host._coverAircraft == aircraft) _host.ShutdownExtractionCover();
            }
            catch (Exception error) { Log.LogError("[ExtractionCover] Optional request gun cleanup failed: " + error); }
        }

        internal static void Depart(GameObject landingPoint)
        {
            // Destroy is deferred by Unity; drop the trigger before the departure call returns.
            try
            {
                if (_host != null && landingPoint != null && _host._coverPoint == landingPoint) _host.ShutdownExtractionCover();
            }
            catch (Exception error) { Log.LogError("[ExtractionCover] Optional departure gun cleanup failed: " + error); }
        }

        // A covered extraction uses the HH-60 door guns. If the HH-60 look failed
        // to build, the UH-60 gets the added extraction guns instead.
        private HelicopterModel CoverModel
        {
            get
            {
                var visual = _coverAircraft != null ? _coverAircraft.GetComponent<VisualInstance>() : null;
                return visual != null && !visual.HasFailed ? HelicopterModel.HH60 : HelicopterModel.UH60;
            }
        }

        partial void TickExtractionCover()
        {
            if (!CoverWindowActive)
            {
                if (_coverHasRequest || _coverWorld != null) ShutdownExtractionCover();
                return;
            }
            if (_coverFailed) return;
            try
            {
                GameWorld world;
                Player caller;
                string reason;
                bool available = _dedicatedPickup
                    ? TryGetPickupCaller(out world, out caller, out reason)
                    : TryGetLocalRaid(out world, out caller, out reason);
                if (!available)
                { DisposeExtractionCoverRuntime(); CoverStatus(reason); return; }
                var model = CoverModel;
                if (_coverWorld != null && (_coverWorld != world || _coverCaller != caller || _coverModel != model))
                    DisposeExtractionCoverRuntime();
                _coverWorld = world;
                _coverCaller = caller;
                _coverModel = model;
                if (_coverTargeting == null && !PrepareExtractionCover()) return;

                float dt = Time.deltaTime;
                _coverPresentation.Tick(dt);
                bool validStep = EscortBenchSafetyPolicy.Finite(dt) && dt > 0f && dt <= .25f;
                TickCoveredExtraction(dt, validStep && Time.timeScale > 0f);
            }
            catch (Exception error)
            {
                _coverFailed = true;
                DisposeExtractionCoverRuntime();
                Log.LogError("[CoveredExtraction] Cover stopped for this pickup. " + error);
            }
        }

        private void TickCoveredExtraction(float dt, bool activeFrame)
        {
            if (!activeFrame)
            {
                _coverTargeting.Suspend("covered extraction paused");
                _coverRightTargeting?.Suspend("covered extraction paused");
                SuspendCoverBursts();
                return;
            }
            // Both guns track first, then each gun may fire one round.
            _coverTargeting.Tick(dt);
            _coverRightTargeting?.Tick(dt);
            TickCoverGun(0, _coverTargeting);
            if (_coverRightTargeting != null) TickCoverGun(1, _coverRightTargeting);
            ReportCoveredExtraction(false);
        }

        private void TickCoverGun(int index, EscortBenchTargeting targeting)
        {
            var burst = _coverBursts[index];
            if (burst == null) return;
            bool request = burst.Tick(Time.time, targeting.EligibleTargetId, out var expectedTarget);
            targeting.InBurst = burst.InBurst;
            bool walking = _coverDoorGun.WalkOnto;
            if (_coverAimGeneration[index] != burst.AimGeneration)
            {
                // A new burst: choose its aim near the target, then settle on it.
                _coverAimGeneration[index] = burst.AimGeneration;
                targeting.ClearBurstAim();
                string why = "no eligible target";
                bool aimed;
                if (walking)
                {
                    _coverWalkFrom[index] = SuppressionAim.WalkStart(_coverAimRandom);
                    _coverWalkTo[index] = SuppressionAim.WalkEnd(_coverAimRandom, _coverDoorGun.AimError);
                    aimed = !string.IsNullOrEmpty(burst.TargetId) &&
                        targeting.SetWalkAim(burst.TargetId, _coverWalkFrom[index], out why);
                }
                else
                {
                    _coverBurstCenter[index] = SuppressionAim.NextBurstCenter(_coverAimRandom, out _);
                    aimed = !string.IsNullOrEmpty(burst.TargetId) &&
                        targeting.SetSuppressionAim(burst.TargetId, _coverBurstCenter[index], out why);
                }
                if (!aimed)
                {
                    burst.Suspend(Time.time);
                    targeting.ClearBurstAim();
                    CoverStatus(GunName(index) + " door gun aim withheld: " + why);
                }
                return;
            }
            if (walking && !string.IsNullOrEmpty(burst.TargetId))
            {
                // The gunner walks the burst from its first impacts onto the target (DoorGunFire.WalkFraction).
                if (!burst.InBurst) _coverFirstRoundAt[index] = Time.time;
                float walked = DoorGunFire.WalkFraction(Time.time - _coverFirstRoundAt[index], _coverDoorGun.WalkIn);
                targeting.SetWalkAim(burst.TargetId, SuppressionAim.Walk(_coverWalkFrom[index], _coverWalkTo[index], walked), out _);
            }
            if (!request) return;
            bool accepted = false;
            string reason;
            if (targeting.TryGetSuppressionShot(expectedTarget, out var origin, out var direction, out var ammo, out reason))
            {
                // A suppressive round has no intended target.
                accepted = _coverBallistics.Fire(origin, direction, null, ammo);
                if (!accepted) reason = "native projectile submission refused";
            }
            if (!accepted && targeting.LastRefusalWasTracking)
            {
                // Only the barrel still following the aim: the burst holds this round and goes on (DoorGunFire.HoldLimitSeconds).
                burst.RecordHold(Time.time, expectedTarget);
                return;
            }
            burst.RecordResult(Time.time, expectedTarget, accepted);
            if (!accepted)
            {
                CoverStatus(GunName(index) + " door gun held fire: " + reason);
                return;
            }
            _coverRoundsFired[index]++;
            _coverPresentation.PlayMuzzleFlash(targeting.SelectedBarrel, origin, direction);
            _coverPresentation.PlayGunshot(origin, index);
            // No per-round re-aim (it made the barrel chase a new point and ended the burst early): a
            // near-miss aim stays on its burst center, a walking aim moves smoothly; the spread cone scatters the rounds.
        }

        private void SuspendCoverBursts()
        {
            for (int i = 0; i < 2; i++) _coverBursts[i]?.Suspend(Time.time);
            _coverTargeting?.ClearBurstAim();
            _coverRightTargeting?.ClearBurstAim();
        }

        private static string GunName(int index) => index == 0 ? "Left" : "Right";

        private void ReportCoveredExtraction(bool final)
        {
            if (!final && Time.time < _coverNextReport) return;
            _coverNextReport = Time.time + 5f;
            int left = _coverRoundsFired[0], right = _coverRoundsFired[1];
            if (left + right == 0 && !final) return;
            CoverStatus((final ? "Covered extraction ended. " : "Door guns firing. ") + "Rounds fired: left " + left +
                ", right " + right + " (limit " + CoveredRoundsPerGun + " per gun).");
        }

        private bool PrepareExtractionCover()
        {
            string marker;
            if (_coverModel == HelicopterModel.HH60)
            {
                var visual = FindDescendant(_coverMain, MarkerName);
                if (visual == null || !visual.gameObject.activeInHierarchy)
                { CoverStatus("Waiting for HH-60 door guns."); return false; }
                marker = MarkerName;
            }
            else
            {
                if (_coverGuns == null) _coverGuns = new ExtractionGunVisuals(_coverMain);
                if (!_coverGuns.TryPrepare(out var reason)) { CoverStatus(reason); return false; }
                marker = ExtractionGunVisuals.MarkerName;
            }
            // The native service root is on the ground. Its animated main bone is
            // the same body-relative basis used by the prepared escort gun rig.
            _coverBallistics = new EscortBenchBallistics(_coverCaller);
            DoorGunSettings doorGun = DoorGun;
            float hullSpeed = _coverArrived ? 70f : _coverInboundHullSpeed;
            // Each door gun tracks and fires on its own, as in the escort patrol.
            _coverTargeting = new EscortBenchTargeting(_coverMain.gameObject, _coverCaller,
                _coverBallistics, true, 0, marker, _dedicatedPickup ? EscortBridge.Roster : null);
            _coverRightTargeting = new EscortBenchTargeting(_coverMain.gameObject, _coverCaller,
                _coverBallistics, true, 1, marker, _dedicatedPickup ? EscortBridge.Roster : null);
            _coverRightTargeting.SetHullMotionSpeed(hullSpeed);
            _coverTargeting.SetSpread(doorGun.Spread);
            _coverRightTargeting.SetSpread(doorGun.Spread);
            _coverDoorGun = doorGun;
            Log.LogInfo("[CoveredExtraction] Door guns: " + doorGun.Rpm.ToString("0") + " rpm, bursts of " + doorGun.BurstMin + "-" +
                doorGun.BurstMax + " rounds, pause " + doorGun.Pause.ToString("0.0") + " s, settle " + doorGun.Settle.ToString("0.0") +
                " s, spread " + doorGun.Spread.ToString("0.00") + " degrees, damage x" + doorGun.Damage.ToString("0.00") + ", " +
                (doorGun.WalkOnto ? "walking fire onto the target in " + doorGun.WalkIn.ToString("0.0") + " s, aim error " +
                    doorGun.AimError.ToString("0.0") + " m." : "near-miss suppression only."));
            _coverAimRandom = new System.Random(Guid.NewGuid().GetHashCode());
            for (int i = 0; i < 2; i++)
            {
                // The round limit is for the whole pickup, also after a restart of the guns.
                int remaining = CoveredRoundsPerGun - _coverRoundsFired[i];
                _coverBursts[i] = remaining > 0
                    ? new EscortBurstController(remaining, doorGun.Profile) : null;
                _coverAimGeneration[i] = 0;
            }
            _coverTargeting.SetHullMotionSpeed(hullSpeed);
            _coverPresentation = new EscortBenchAircraft(_coverMain.gameObject, weaponsOnly: true, gunMarkerName: marker);
            int generation = ++_coverGeneration;
            _coverEffectsIterator = LoadExtractionCoverEffects(_coverPresentation, generation);
            _coverEffectsLoad = StartCoroutine(_coverEffectsIterator);
            CoverStatus("Covered pickup ready.");
            return true;
        }

        private IEnumerator LoadExtractionCoverEffects(EscortBenchAircraft presentation, int generation)
        {
            Func<bool> current = () => generation == _coverGeneration && CoverWindowActive;
            foreach (var load in new[] { presentation.LoadGunshotAudio(current), presentation.LoadMuzzleFlash(current) })
            {
                try
                {
                    while (current())
                    {
                        bool moved;
                        try { moved = load.MoveNext(); }
                        catch (Exception error)
                        { Log.LogWarning("[ExtractionCover] Optional gun effect unavailable: " + error); break; }
                        if (!moved) break;
                        yield return load.Current;
                    }
                }
                finally { (load as IDisposable)?.Dispose(); }
            }
        }

        private void CoverStatus(string message)
        {
            if (message == _coverMessage) return;
            _coverMessage = message;
            Log.LogInfo("[CoveredExtraction] " + message);
        }

        private void DisposeExtractionCoverRuntime()
        {
            ++_coverGeneration;
            try { if (_coverEffectsLoad != null) StopCoroutine(_coverEffectsLoad); }
            catch (Exception error) { Log.LogWarning("[ExtractionCover] Effect coroutine cleanup: " + error); }
            _coverEffectsLoad = null;
            DisposeCoverResource(_coverEffectsIterator as IDisposable);
            _coverEffectsIterator = null;
            DisposeCoverResource(_coverTargeting); _coverTargeting = null;
            DisposeCoverResource(_coverRightTargeting); _coverRightTargeting = null;
            DisposeCoverResource(_coverBallistics); _coverBallistics = null;
            DisposeCoverResource(_coverPresentation); _coverPresentation = null;
            DisposeCoverResource(_coverGuns); _coverGuns = null;
            for (int i = 0; i < 2; i++) { _coverBursts[i] = null; _coverAimGeneration[i] = 0; }
            _coverAimRandom = null;
            _coverWorld = null; _coverCaller = null;
        }

        private static void DisposeCoverResource(IDisposable resource)
        {
            try { resource?.Dispose(); }
            catch (Exception error) { Log.LogWarning("[ExtractionCover] Optional resource cleanup: " + error); }
        }

        partial void ShutdownExtractionCover()
        {
            if (_coverRoundsFired[0] + _coverRoundsFired[1] > 0) ReportCoveredExtraction(true);
            DisposeExtractionCoverRuntime();
            _coverPoint = null; _coverAircraft = null; _coverMain = null;
            _coverCancellation = default;
            _coverInboundHullSpeed = 0f;
            _coverHasRequest = _coverArrived = false;
            _coverFailed = false; _coverMessage = null;
            if (_dedicatedPickup) EscortBridge.Roster.Reset();
            _dedicatedPickup = false;
            _coverRoundsFired[0] = _coverRoundsFired[1] = 0;
            _coverNextReport = 0f;
        }
    }
}
