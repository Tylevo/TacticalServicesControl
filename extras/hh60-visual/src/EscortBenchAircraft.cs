using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TscHh60Visual
{
    // Presentation for one explicitly spawned test aircraft, or owned weapon
    // effects on a live extraction aircraft. This never fires a projectile.
    internal sealed class EscortBenchAircraft : IDisposable
    {
        private const string BallisticType = "EFT.Ballistics.BallisticCollider";
        private const float NativeRotorDegreesPerSecond = 675f;
        private readonly GameObject _aircraft;
        private readonly bool _weaponsOnly;
        private readonly string _gunMarkerName;
        private readonly Transform _mainRotor, _tailRotor;
        private readonly Quaternion _mainRest, _tailRest;
        private readonly AudioSource _engineClose, _engineDistant, _rotorClose, _rotorDistant;
        private readonly AudioSource[] _loops;
        private readonly AudioClip[] _gunTails = new AudioClip[3];
        private readonly AudioClip[] _gunLoops = new AudioClip[3];
        // Single-shot mode (an EFT 1.0 bank, such as Sound Engine Backport's): the shot variants per distance.
        private AudioClip[][] _gunShots;
        private bool _shotMode;
        private readonly Dictionary<AudioSource, (float From, float Start)> _fading = new Dictionary<AudioSource, (float From, float Start)>();
        private readonly List<AudioSource> _fadeDone = new List<AudioSource>();
        // Shot sets per gun (each shot fades as the next starts; the last of a burst rings out with its own echo).
        private const int ShotSets = 4;
        // Each shot's pitch varies by up to this share either way.
        private const float ShotPitchJitter = 0.03f;
        // One fire voice per gun (left, right, and the manual trigger's): the NSV
        // fire loop while rounds keep coming, the NSV echo once when they stop.
        private readonly GunVoice[] _voices = new GunVoice[3];
        private readonly float _roundInterval = Hh60Controller.DoorGun.Interval;
        private readonly float _loopPitch = DoorGunFire.LoopPitch(Hh60Controller.DoorGun.Rpm);
        private readonly float _soundVolume = Hh60Controller.DoorGunSoundVolume;
        private readonly float _distantVolume = Hh60Controller.DoorGunDistantVolume;
        private static AnimationCurve _gunRolloff;

        // The audio thread needs a short lead for sample-exact scheduled starts and stops.
        private const double ScheduleLead = 0.03;
        // The fire loop runs on this far under the echo's first shot, so its cut is never heard.
        private const double LoopOverlap = 0.012;
        // Echo sets per gun (an echo rings about 7 s; a new burst never cuts one short).
        private const int TailSets = 4;
        private readonly System.Random _loopRandom = new System.Random(Guid.NewGuid().GetHashCode());
        private AudioMixerGroup _gunMixer;
        private bool _gunMixerSearched, _voiceChecked;
        private float _voiceCheckAt = -1f;
        private int _voiceCheckIndex = -1;

        private sealed class GunVoice
        {
            internal GameObject Holder;
            // Two loop sets (close, distant, far): a new burst starts on the other
            // set while the last one runs on to its scheduled end.
            internal readonly AudioSource[][] Loops = { new AudioSource[3], new AudioSource[3] };
            internal readonly List<AudioSource[]> Tails = new List<AudioSource[]>();
            internal int Set, NextTail, NextShotSet;
            internal readonly List<AudioSource[]> Shots = new List<AudioSource[]>();
            internal AudioSource[] LastShot;
            internal readonly int[] LastVariant = { -1, -1, -1 };
            // The burst's loop start: its DSP time and its place in the clip, seconds.
            internal double StartDsp, StartAt;
            internal bool Firing;
            internal float LastRound;
            // When this burst's first round came (the later of two guns plays quieter), and the duck now.
            internal float BurstStart;
            internal float Duck = 1f;
            // Single-shot mode: the distance set this gun played last (-1: none yet).
            internal int ShotSetIndex = -1;
        }
        private EscortGunshotAudio _gunshotAssets;
        private EscortMuzzleFlash _muzzleFlash;
        private readonly List<AudioSource> _shotSources = new List<AudioSource>();
        private readonly AnimationCurve _closeMix = new AnimationCurve(
            new Keyframe(0f, 1f, -.00001496098048f, -.00001496098048f),
            new Keyframe(250f, 0f, -.007630655076f, -.007630655076f));
        private Transform _listener;
        private float _nextListenerSearch, _nextGunshotSearch, _phase;
        private bool _started, _paused, _disposed, _warnedMissingGunshot, _warnedGunshotFailure;

        // Loop mode needs the three fire loops (the echoes are optional); single-shot mode a shot per distance.
        internal bool HasGunshotAudio => !_disposed && (_shotMode ? ShotsReady()
            : ClipReady(_gunLoops[0]) && ClipReady(_gunLoops[1]) && ClipReady(_gunLoops[2]));

        private bool ShotsReady()
        {
            if (_gunShots == null || _gunShots.Length < 3) return false;
            foreach (var group in _gunShots)
            {
                bool any = false;
                if (group != null) foreach (var clip in group) any |= ClipReady(clip);
                if (!any) return false;
            }
            return true;
        }
        private static bool ClipReady(AudioClip clip) => clip != null && clip.loadState == AudioDataLoadState.Loaded;

        // arrivalDistance > 0 asks for a fly-in start that far out (see
        // EscortArrivalMath). Without a clear fly-in route, the nearby start is used.
        internal static GameObject Prepare(GameObject prefab, Transform caller, float height = 40f,
            float arrivalDistance = 0f, Vector3? mark = null)
        {
            if (prefab == null || caller == null) throw new ArgumentNullException(prefab == null ? nameof(prefab) : nameof(caller));
            if (float.IsNaN(height) || float.IsInfinity(height) || height < 40f || height > 100f)
                throw new ArgumentOutOfRangeException(nameof(height));
            // Instantiate directly beneath an already inactive parent. Deactivating
            // a root after Instantiate would be too late to prevent UH60.Awake.
            var staging = new GameObject("TSC escort bench inactive staging");
            staging.SetActive(false);
            GameObject clone = null;
            try
            {
                clone = Object.Instantiate(prefab, staging.transform, false);
                clone.name = "TSC escort test";
                clone.SetActive(false);
                foreach (AudioSource source in clone.GetComponentsInChildren<AudioSource>(true))
                {
                    source.playOnAwake = false;
                    source.Stop();
                    source.enabled = false;
                }
                foreach (Animator animator in clone.GetComponentsInChildren<Animator>(true))
                {
                    animator.enabled = false;
                    Object.DestroyImmediate(animator);
                }
                foreach (ParticleSystem particles in clone.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.MainModule mainModule = particles.main;
                    mainModule.playOnAwake = false;
                    particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particles.Clear(true);
                }
                foreach (TrailRenderer trail in clone.GetComponentsInChildren<TrailRenderer>(true))
                {
                    trail.emitting = false;
                    trail.Clear();
                    trail.enabled = false;
                }

                MonoBehaviour[] nativeScripts = clone.GetComponentsInChildren<MonoBehaviour>(true);
                int retainedBallistics = 0;
                foreach (MonoBehaviour script in nativeScripts)
                {
                    if (script == null) throw new InvalidOperationException("Escort prefab contains an unresolved native script.");
                    string type = script.GetType().FullName;
                    if (type == BallisticType)
                    {
                        // Verified game IL: Awake only calls Associate(TypeOfMaterial),
                        // which assigns the inherited physical-material field. Its base
                        // declares no service/event/lifecycle initialization.
                        retainedBallistics++;
                        continue;
                    }
                    if (type != "SamSWAT.FireSupport.ArysReloaded.Unity.UH60Behaviour" &&
                        type != "SamSWAT.FireSupport.ArysReloaded.Unity.SimpleSpinBlur" &&
                        type != "EFT.Visual.LightFlicker")
                        throw new InvalidOperationException("Unreviewed native escort component: " + type);
                    script.enabled = false;
                    // Deferred destruction could leave native Awake reachable when
                    // the caller activates the returned clone in the same frame.
                    Object.DestroyImmediate(script);
                }
                foreach (MonoBehaviour script in clone.GetComponentsInChildren<MonoBehaviour>(true))
                    if (script == null || script.GetType().FullName != BallisticType)
                        throw new InvalidOperationException("Escort service component survived preparation.");
                foreach (Light light in clone.GetComponentsInChildren<Light>(true)) light.enabled = false;
                foreach (Rigidbody body in clone.GetComponentsInChildren<Rigidbody>(true))
                {
                    body.isKinematic = true;
                    body.useGravity = false;
                }

                Collider[] colliders = clone.GetComponentsInChildren<Collider>(true);
                if (colliders.Length != 21 || retainedBallistics != 14)
                    throw new InvalidOperationException("Unexpected UH60 collision contract: " + colliders.Length + " colliders / " + retainedBallistics + " ballistic components.");
                Transform main = RequiredTransform(clone, "b_vhc_main");
                Transform bodyTransform = RequiredTransform(clone, "b_vhc_body");
                main.localPosition = Vector3.zero;
                bodyTransform.localPosition = Vector3.zero;
                // Keep the serialized body -90 degree X correction and all child
                // collider transforms; resetting body rotation would rotate the hull.
                Vector3 forward = Vector3.ProjectOnPlane(caller.forward, Vector3.up);
                if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
                forward.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                clone.transform.SetParent(null, false);
                Quaternion heading = Quaternion.LookRotation(forward, Vector3.up);
                Vector3 initialPosition = caller.position + right * 65f + Vector3.up * height;
                Physics.SyncTransforms();
                var overlap = new Collider[64];
                bool placed = false;
                string blocker = string.Empty;
                if (arrivalDistance > 0f && EscortFlightMath.IsFinite(arrivalDistance))
                    placed = TryPlaceFlyIn(clone, caller, forward, height, arrivalDistance, mark, overlap, out blocker);
                for (int attempt = 0; !placed && attempt < 6; attempt++)
                {
                    Vector3 position = initialPosition + Vector3.up * (10f * attempt);
                    if (!HasClearance(clone, position, heading, overlap, out blocker)) continue;
                    clone.transform.SetPositionAndRotation(position, heading);
                    placed = true;
                    if (attempt != 0) Hh60Controller.Log?.LogInfo("[EscortBench] Raised test placement by " + (attempt * 10) + " m for world clearance.");
                    break;
                }
                if (!placed) throw new InvalidOperationException("[EscortBench] No clear test aircraft space after six bounded placement attempts. Last obstruction: " + blocker);
                Hh60Controller.Log?.LogInfo("[EscortBench] Prepared inactive: 21 original colliders and 14 ballistic material components retained; extraction, flicker, spin-blur and Animator removed before activation.");
                GameObject result = clone;
                clone = null;
                return result;
            }
            finally
            {
                if (clone != null) Object.DestroyImmediate(clone);
                Object.DestroyImmediate(staging);
            }
        }

        internal EscortBenchAircraft(GameObject aircraft, bool weaponsOnly = false, string gunMarkerName = Hh60Controller.MarkerName)
        {
            if (aircraft == null) throw new ArgumentNullException(nameof(aircraft));
            _aircraft = aircraft;
            _gunMarkerName = gunMarkerName ?? throw new ArgumentNullException(nameof(gunMarkerName));
            _weaponsOnly = weaponsOnly;
            if (weaponsOnly)
            {
                // A real extraction keeps its Animator, rotor transforms and
                // engine audio under TSC ownership. Own only effects we create.
                _loops = Array.Empty<AudioSource>();
                RefreshGunshotClips();
                return;
            }
            ValidateReady(aircraft);
            _mainRotor = RequiredTransform(aircraft, "b_vhc_rotor");
            _tailRotor = RequiredTransform(aircraft, "b_vhc_rotor_tail");
            _mainRest = _mainRotor.localRotation;
            _tailRest = _tailRotor.localRotation;
            _engineClose = RequiredLoop(aircraft, "engines_close", "UH60_engine_close");
            _engineDistant = RequiredLoop(aircraft, "engines_distant", "UH60_engine_distant");
            _rotorClose = RequiredLoop(aircraft, "rotor_close", "UH60_rotors_close");
            _rotorDistant = RequiredLoop(aircraft, "rotor_distant", "UH60_rotors_distant");
            _loops = new[] { _engineClose, _engineDistant, _rotorClose, _rotorDistant };
            AudioMixerGroup mixer = FindTechnicalMixer();
            foreach (AudioSource source in _loops)
            {
                source.Stop();
                source.playOnAwake = false;
                source.loop = true;
                source.mute = false;
                source.pitch = 1f;
                source.volume = 0f;
                source.spatialBlend = 1f;
                source.enabled = true;
                if (mixer != null) source.outputAudioMixerGroup = mixer;
                // Preserve the native clip, custom rolloff, range and doppler setup.
            }
            RefreshGunshotClips();
        }

        internal static void ValidateReady(GameObject aircraft)
        {
            if (aircraft == null || aircraft.activeInHierarchy || aircraft.activeSelf)
                throw new InvalidOperationException("Escort bench must remain inactive until presentation is ready.");
            if (aircraft.GetComponentsInChildren<Animator>(true).Length != 0)
                throw new InvalidOperationException("Native Animator survived escort preparation.");
            int ballisticCount = 0, visualCount = 0;
            foreach (MonoBehaviour script in aircraft.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script != null && script.GetType().FullName == BallisticType) { ballisticCount++; continue; }
                if (script is VisualInstance visual && visual.IsReady) { visualCount++; continue; }
                throw new InvalidOperationException("Escort activation blocked by unready or unreviewed script: " + (script == null ? "missing script" : script.GetType().FullName));
            }
            if (ballisticCount != 14 || visualCount != 1 || aircraft.GetComponentsInChildren<Collider>(true).Length != 21)
                throw new InvalidOperationException("Escort activation requires the verified hull and exactly one completed HH60 visual.");
            Transform main = RequiredTransform(aircraft, "b_vhc_main");
            Transform body = RequiredTransform(aircraft, "b_vhc_body");
            if (main.localPosition.sqrMagnitude > .000001f || body.localPosition.sqrMagnitude > .000001f ||
                Quaternion.Angle(body.localRotation, Quaternion.Euler(-90f, 0f, 0f)) > .01f)
                throw new InvalidOperationException("Escort native body transform no longer matches the verified upright basis.");
            Physics.SyncTransforms();
            if (!HasClearance(aircraft, aircraft.transform.position, aircraft.transform.rotation, new Collider[64], out string blocker))
                throw new InvalidOperationException("[EscortBench] Aircraft space is obstructed before activation: " + blocker);
        }

        internal IEnumerator LoadGunshotAudio(Func<bool> stillCurrent)
        {
            if (_disposed || _gunshotAssets != null) yield break;
            var assets = _gunshotAssets = new EscortGunshotAudio();
            var load = assets.Load(() => !_disposed && stillCurrent != null && stillCurrent());
            bool completed = false;
            try
            {
                while (load.MoveNext()) yield return load.Current;
                if (_disposed || stillCurrent == null || !stillCurrent()) yield break;
                var main = assets.Main;
                if (main != null)
                {
                    var tails = assets.Tails;
                    if (tails != null) Array.Copy(tails, _gunTails, _gunTails.Length);
                    else Array.Clear(_gunTails, 0, _gunTails.Length);
                    _shotMode = !assets.MainIsLoop;
                    if (_shotMode) _gunShots = main;
                    else for (int i = 0; i < 3; i++) _gunLoops[i] = main[i][0];
                    Hh60Controller.Log?.LogInfo("[EscortBench] Native NSV gun audio ready from " + EscortGunshotAudio.BundleKey + ", " +
                        (_shotMode ? "single shots (an EFT 1.0 bank: each round plays a shot, the one before fades)"
                            : "fire loop and release echo (loop pitch " + _loopPitch.ToString("0.000") + " for " + (60f / _roundInterval).ToString("0") + " rpm)") +
                        ": " + assets.Describe() + (assets.TailFailure != null ? "; no release echoes: " + assets.TailFailure : "") + ".");
                }
                else
                {
                    RefreshGunshotClips();
                    Hh60Controller.Log?.LogWarning("[EscortBench] Native gunshot audio preparation unavailable: " +
                        (assets.Failure ?? "cancelled") + ". Existing loaded clips remain available; shot simulation is unaffected.");
                }
                completed = true;
            }
            finally
            {
                (load as IDisposable)?.Dispose();
                if (!completed) assets.Dispose();
            }
        }

        internal IEnumerator LoadMuzzleFlash(Func<bool> stillCurrent)
        {
            if (_disposed || _muzzleFlash != null) yield break;
            var flash = _muzzleFlash = new EscortMuzzleFlash(_aircraft, _gunMarkerName);
            var load = flash.Load(() => !_disposed && stillCurrent != null && stillCurrent());
            bool completed = false;
            try
            {
                while (load.MoveNext()) yield return load.Current;
                completed = !_disposed && stillCurrent != null && stillCurrent();
            }
            finally
            {
                (load as IDisposable)?.Dispose();
                if (!completed) flash.Dispose();
            }
        }

        internal void PlayMuzzleFlash(Transform barrel, Vector3 origin, Vector3 direction)
        {
            _muzzleFlash?.Pulse(barrel, origin, direction);
        }

        internal void Tick(float dt)
        {
            if (_disposed || _aircraft == null || !_aircraft.activeInHierarchy) return;
            if (float.IsNaN(dt) || float.IsInfinity(dt)) return;
            _muzzleFlash?.Tick(dt);
            if (dt <= 0f)
            {
                if ((_started || _weaponsOnly) && !_paused)
                {
                    // A paused game ends each fire loop (its scheduled times run on the audio clock).
                    StopGunLoopsNow();
                    foreach (AudioSource source in _loops) if (source != null) source.Pause();
                    foreach (AudioSource source in _shotSources) if (source != null) source.Pause();
                    _paused = true;
                }
                return;
            }
            if (_paused)
            {
                foreach (AudioSource source in _loops) if (source != null) source.UnPause();
                foreach (AudioSource source in _shotSources) if (source != null) source.UnPause();
                _paused = false;
            }
            TickGunVoices();
            if (_weaponsOnly) return;
            _phase = Mathf.Repeat(_phase + Mathf.Min(dt, .25f) * NativeRotorDegreesPerSecond, 360f);
            // anim_uh60_rotors binding hashes map main Euler Z and tail Euler X
            // to the same 675 degrees/second. VisualInstance copies these deltas.
            if (_mainRotor != null) _mainRotor.localRotation = _mainRest * Quaternion.AngleAxis(_phase, Vector3.forward);
            if (_tailRotor != null) _tailRotor.localRotation = _tailRest * Quaternion.AngleAxis(_phase, Vector3.right);

            float close = Mathf.Clamp01(_closeMix.Evaluate(ListenerDistance(_rotorClose.transform.position)));
            _rotorClose.volume = close;
            _engineClose.volume = Mathf.Clamp01(close - .2f);
            _rotorDistant.volume = _engineDistant.volume = 1f - close;
            if (!_started)
            {
                foreach (AudioSource source in _loops) source.Play();
                _started = true;
                Hh60Controller.Log?.LogInfo("[EscortBench] Native helicopter audio started: four loop sources, original rolloff and close/distant volume curve. Door sounds remain disabled.");
            }
        }

        internal void PlayGunshot(Vector3 muzzle) => PlayGunshot(muzzle, -1);

        // One round of gun 0 (left), 1 (right) or -1 (the manual trigger): its fire loop starts with the first round of a burst
        // and keeps going while rounds keep coming; TickGunVoices stops it and plays the echo once they stop.
        internal void PlayGunshot(Vector3 muzzle, int gun)
        {
            try { PlayGunshotCore(muzzle, gun < 0 || gun > 1 ? 2 : gun); }
            catch (Exception error) { WarnGunshotFailure(error); }
        }

        private void WarnGunshotFailure(Exception error)
        {
            if (_warnedGunshotFailure) return;
            _warnedGunshotFailure = true;
            Hh60Controller.Log?.LogWarning("[EscortBench] Optional gunshot audio failed; flight and shot simulation continue: " + error.Message);
        }

        private void PlayGunshotCore(Vector3 muzzle, int voiceIndex)
        {
            if (_disposed || _aircraft == null || !_aircraft.activeInHierarchy || Time.timeScale <= 0f) return;
            if (!HasGunshotAudio && Time.unscaledTime >= _nextGunshotSearch)
            {
                _nextGunshotSearch = Time.unscaledTime + 1f;
                RefreshGunshotClips();
            }
            if (!HasGunshotAudio)
            {
                if (!_warnedMissingGunshot)
                {
                    _warnedMissingGunshot = true;
                    Hh60Controller.Log?.LogWarning("[EscortBench] Gunshot audio unavailable after native loading: " +
                        (_gunshotAssets?.Failure ?? "audio preparation was not requested") + ". Shot simulation is unchanged.");
                }
                return;
            }
            GunVoice voice = _voices[voiceIndex] ?? (_voices[voiceIndex] = CreateVoice(voiceIndex));
            voice.Holder.transform.position = muzzle;
            float distance = ListenerDistance(muzzle);
            if (!voice.Firing) voice.BurstStart = Time.time;
            voice.Duck = DuckFor(voiceIndex);
            float gain = GunGain * voice.Duck;
            if (_shotMode)
            {
                // An EFT 1.0 bank: this round's own shot; the shot before fades out under it.
                PlayShot(voice, distance, gain);
                if (!voice.Firing) ScheduleVoiceCheck(voiceIndex);
                voice.Firing = true;
                voice.LastRound = Time.time;
                return;
            }

            if (!voice.Firing)
            {
                // A new burst: the other loop set starts at a random shot of the loop (no two bursts begin alike),
                // scheduled on the audio clock so its place in the clip is known to the sample.
                voice.Set = 1 - voice.Set;
                double length = _gunLoops[0].length;
                voice.StartAt = DoorGunFire.LoopStartAt(length, _loopRandom.NextDouble());
                voice.StartDsp = AudioSettings.dspTime + ScheduleLead;
                for (int i = 0; i < 3; i++)
                {
                    var source = voice.Loops[voice.Set][i];
                    var clip = _gunLoops[i];
                    source.Stop();
                    source.clip = clip;
                    source.pitch = _loopPitch;
                    source.volume = gain * DoorGunFire.VoiceWeight(i, distance) * DoorGunFire.SetVolume(i, _soundVolume, _distantVolume);
                    source.timeSamples = Mathf.Clamp((int)(voice.StartAt * clip.frequency), 0, Math.Max(0, clip.samples - 1));
                    source.PlayScheduled(voice.StartDsp);
                }
                voice.Firing = true;
                ScheduleVoiceCheck(voiceIndex);
            }
            else
            {
                for (int i = 0; i < 3; i++)
                    voice.Loops[voice.Set][i].volume = gain * DoorGunFire.VoiceWeight(i, distance) * DoorGunFire.SetVolume(i, _soundVolume, _distantVolume);
            }
            voice.LastRound = Time.time;
        }

        // Once a gun's rounds stop: its fire loop ends at the start of its next
        // shot, and the NSV echo (which begins with a shot) starts at that same
        // audio-clock moment, as EFT ends a full-auto burst. No cut mid-shot.
        private void TickGunVoices()
        {
            CheckGunVoiceOnce();
            TickFades();
            float stopAfter = DoorGunFire.LoopStopAfter(_roundInterval);
            for (int v = 0; v < _voices.Length; v++)
            {
                var voice = _voices[v];
                if (voice == null || !voice.Firing || Time.time - voice.LastRound < stopAfter) continue;
                voice.Firing = false;
                // Single shots: the burst's last shot rings out with its own echo.
                if (_shotMode) continue;
                double now = AudioSettings.dspTime + ScheduleLead;
                double length = _gunLoops[0] != null ? _gunLoops[0].length : 0.0;
                double pitch = _loopPitch > 0f ? _loopPitch : 1f;
                double position = voice.StartAt + Math.Max(0.0, now - voice.StartDsp) * pitch;
                double end = voice.StartDsp + (DoorGunFire.NextShotStart(position, length) - voice.StartAt) / pitch;
                if (!(end >= now)) end = now;
                var loops = voice.Loops[voice.Set];
                for (int i = 0; i < 3; i++) loops[i].SetScheduledEndTime(end + LoopOverlap);
                float distance = ListenerDistance(voice.Holder.transform.position);
                float gain = GunGain * voice.Duck;
                AudioSource[] tails = NextTailSet(voice);
                for (int i = 0; i < 3; i++)
                {
                    float weight = DoorGunFire.VoiceWeight(i, distance);
                    if (!(weight > 0.001f) || !ClipReady(_gunTails[i])) continue;
                    var tail = tails[i];
                    tail.Stop();
                    tail.clip = _gunTails[i];
                    tail.pitch = 1f;
                    tail.volume = gain * weight * DoorGunFire.SetVolume(i, _soundVolume, _distantVolume);
                    tail.PlayScheduled(end);
                }
            }
        }

        // The later of two guns firing together plays quieter (DoorGunFire.Duck); a lone gun plays at full volume.
        private float DuckFor(int index)
        {
            var voice = _voices[index];
            float now = Time.time;
            for (int other = 0; other < _voices.Length; other++)
            {
                var o = _voices[other];
                if (other == index || o == null) continue;
                float duck = DoorGunFire.Duck(DoorGunFire.OtherGunActive(now, o.LastRound),
                    DoorGunFire.StartedLater(voice.BurstStart, index, o.BurstStart, other));
                if (duck < 1f) return duck;
            }
            return 1f;
        }

        // One round in single-shot mode: one distance set only (close, distant or far: DoorGunFire.ShotSet), a shot
        // variant not played last, its pitch a little varied. Two sets at once would double every round in the blend zones.
        private void PlayShot(GunVoice voice, float distance, float gain)
        {
            var previous = voice.LastShot;
            if (previous != null)
                foreach (var source in previous)
                    if (source != null && source.isPlaying && !_fading.ContainsKey(source)) _fading[source] = (source.volume, Time.unscaledTime);
            var set = NextShotSet(voice);
            int chosen = DoorGunFire.ShotSet(distance, voice.ShotSetIndex);
            voice.ShotSetIndex = chosen;
            for (int i = 0; i < 3; i++)
            {
                var source = set[i];
                _fading.Remove(source);
                source.Stop();
                float weight = DoorGunFire.SetVolume(i, _soundVolume, _distantVolume);
                var group = _gunShots != null && i < _gunShots.Length ? _gunShots[i] : null;
                if (i != chosen || !(weight > 0.001f) || group == null || group.Length == 0) continue;
                int pick = DoorGunFire.PickVariant(group.Length, voice.LastVariant[i], _loopRandom.NextDouble());
                voice.LastVariant[i] = pick;
                var clip = group[pick];
                if (!ClipReady(clip)) continue;
                source.clip = clip;
                source.pitch = 1f + ((float)_loopRandom.NextDouble() * 2f - 1f) * ShotPitchJitter;
                source.volume = gain * weight;
                source.Play();
            }
            voice.LastShot = set;
        }

        private AudioSource[] NextShotSet(GunVoice voice)
        {
            int index = voice.NextShotSet;
            voice.NextShotSet = (index + 1) % ShotSets;
            while (voice.Shots.Count <= index)
                voice.Shots.Add(new[] { NewGunSource(voice.Holder, false), NewGunSource(voice.Holder, false), NewGunSource(voice.Holder, false) });
            return voice.Shots[index];
        }

        // The shots fading under the next one: down to silence over DoorGunFire.ShotCutSeconds, then stopped.
        private void TickFades()
        {
            if (_fading.Count == 0) return;
            float cut = DoorGunFire.ShotCutSeconds(_roundInterval);
            _fadeDone.Clear();
            foreach (var pair in _fading)
            {
                var source = pair.Key;
                float u = (Time.unscaledTime - pair.Value.Start) / cut;
                if (source == null || u >= 1f)
                {
                    if (source != null) source.Stop();
                    _fadeDone.Add(source);
                }
                else source.volume = pair.Value.From * (1f - u);
            }
            foreach (var source in _fadeDone) _fading.Remove(source);
        }

        private void ScheduleVoiceCheck(int voiceIndex)
        {
            if (_voiceChecked || _voiceCheckAt >= 0f) return;
            // Once per helicopter: check a moment later that the gun's sound really plays (in the log).
            _voiceCheckAt = Time.unscaledTime + 0.25f;
            _voiceCheckIndex = voiceIndex;
        }

        // The first burst's fire loop, a moment after it started: playing or not, where in the clip, how loud and where it
        // goes, in the log once (a silent gun is then one line to read).
        private void CheckGunVoiceOnce()
        {
            if (_voiceChecked || _voiceCheckAt < 0f || Time.unscaledTime < _voiceCheckAt) return;
            _voiceChecked = true;
            try
            {
                var voice = _voiceCheckIndex >= 0 && _voiceCheckIndex < _voices.Length ? _voices[_voiceCheckIndex] : null;
                if (voice == null) return;
                var set = _shotMode ? voice.LastShot : voice.Loops[voice.Set];
                if (set == null) return;
                var parts = new List<string>();
                bool heard = false;
                for (int i = 0; i < 3; i++)
                {
                    var s = set[i];
                    heard |= s.isPlaying && s.volume > 0.01f;
                    parts.Add((i == 0 ? "close" : i == 1 ? "distant" : "far") + " " + (s.clip != null ? s.clip.name + " " : "") + (s.isPlaying ? "playing" : "silent") + " at " +
                        s.time.ToString("0.00") + " s, volume " + s.volume.ToString("0.00"));
                }

                float distance = ListenerDistance(voice.Holder.transform.position);
                string setInfo = _shotMode
                    ? "; set " + (voice.ShotSetIndex == 0 ? "close" : voice.ShotSetIndex == 1 ? "distant" : voice.ShotSetIndex == 2 ? "far" : "none")
                    : "; sets crossfaded";
                string line = "[EscortBench] Door gun sound check (" + (_shotMode ? "single shots" : "fire loop") + "): " + string.Join("; ", parts) + "; listener " + distance.ToString("0") +
                    " m" + setInfo + "; two-gun duck " + (voice.Duck < 1f ? "on (x" + voice.Duck.ToString("0.00") + ")" : "off") +
                    "; sound volume " + _soundVolume.ToString("0.00") + ", distant sound volume " + _distantVolume.ToString("0.00") + "; output " + (set[0].outputAudioMixerGroup != null ? "mixer group " + set[0].outputAudioMixerGroup.name : "direct") +
                    "; audio listener volume " + AudioListener.volume.ToString("0.00") + (AudioListener.pause ? " (paused)" : "") + ".";
                // A warning when no voice plays (a log filter that keeps only warnings in raid still shows it).
                if (heard && !AudioListener.pause && AudioListener.volume > 0.01f) Hh60Controller.Log?.LogInfo(line);
                else Hh60Controller.Log?.LogWarning(line + " The door guns may be silent.");
            }
            catch (Exception error)
            {
                Hh60Controller.Log?.LogWarning("[EscortBench] Door gun sound check failed: " + error.Message);
            }
        }

        // Ends every fire loop at once, without an echo (the game is paused).
        private void StopGunLoopsNow()
        {
            foreach (var voice in _voices)
            {
                if (voice == null) continue;
                voice.Firing = false;
                foreach (var set in voice.Loops)
                    foreach (var source in set)
                        if (source != null) source.Stop();
                foreach (var set in voice.Shots)
                    foreach (var source in set)
                        if (source != null) source.Stop();
            }
            _fading.Clear();
        }

        private AudioSource[] NextTailSet(GunVoice voice)
        {
            int index = voice.NextTail;
            voice.NextTail = (voice.NextTail + 1) % TailSets;
            while (voice.Tails.Count <= index)
                voice.Tails.Add(new[] { NewGunSource(voice.Holder, false), NewGunSource(voice.Holder, false), NewGunSource(voice.Holder, false) });
            return voice.Tails[index];
        }

        private GunVoice CreateVoice(int index)
        {
            var voice = new GunVoice { Holder = new GameObject("Escort door gun voice " + index) };
            voice.Holder.transform.SetParent(_aircraft.transform, false);
            for (int set = 0; set < 2; set++)
                for (int i = 0; i < 3; i++)
                    voice.Loops[set][i] = NewGunSource(voice.Holder, true);
            return voice;
        }

        // The door guns play straight to the listener by default, at a level that
        // leaves headroom for the hot NSV recordings (full scale many times a
        // second). The game's gunshot mixer group is an option ("Door guns / Sound
        // through the game's gun mixer"): a mixer mod (Sound Engine Backport) moves
        // the game's sounds to its own mixer and leaves that group silent.
        private float GunGain => GunMixer != null ? .8f : .6f;

        private AudioMixerGroup GunMixer
        {
            get
            {
                if (_gunMixerSearched) return _gunMixer;
                _gunMixerSearched = true;
                if (!Hh60Controller.DoorGunGameMixer)
                {
                    Hh60Controller.Log?.LogInfo("[EscortBench] Door gun voices play direct to the listener (the game's gun mixer is off in the settings).");
                    return _gunMixer = null;
                }

                _gunMixer = FindBetterAudioGroup("GunshotMixerGroup");
                if (_gunMixer != null) Hh60Controller.Log?.LogInfo("[EscortBench] Door gun voices play through the game's gunshot mixer group.");
                else Hh60Controller.Log?.LogWarning("[EscortBench] Gunshot mixer group unavailable; door gun voices play direct at a lower volume.");
                return _gunMixer;
            }
        }

        // A 3D source for the NSV banks (rolloff 1000): full up to 40 m, half by 150 m, faint at 800 m, silent at 1200 m.
        private AudioSource NewGunSource(GameObject holder, bool loop)
        {
            var source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.priority = 64;
            source.volume = GunGain;
            source.maxDistance = 1200f;
            source.minDistance = 1f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, GunRolloff);
            var mixer = GunMixer;
            if (mixer != null) source.outputAudioMixerGroup = mixer;
            _shotSources.Add(source);
            return source;
        }

        private static AnimationCurve GunRolloff => _gunRolloff ?? (_gunRolloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(40f / 1200f, 1f), new Keyframe(150f / 1200f, .55f), new Keyframe(400f / 1200f, .25f),
            new Keyframe(800f / 1200f, .08f), new Keyframe(1f, 0f)));

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _muzzleFlash?.Dispose();
            _muzzleFlash = null;
            foreach (AudioSource source in _loops)
                if (source != null) { source.Stop(); source.enabled = false; }
            foreach (AudioSource source in _shotSources)
                if (source != null) { source.Stop(); Object.Destroy(source.gameObject); }
            _shotSources.Clear();
            Array.Clear(_voices, 0, _voices.Length);
            Array.Clear(_gunTails, 0, _gunTails.Length);
            Array.Clear(_gunLoops, 0, _gunLoops.Length);
            _gunShots = null;
            _fading.Clear();
            _gunshotAssets?.Dispose();
            _gunshotAssets = null;
            // The caller owns the clone. AudioClips, meshes and materials are
            // shared assets and are never destroyed by this presentation helper.
        }

        private float ListenerDistance(Vector3 position)
        {
            if ((_listener == null || !_listener.gameObject.activeInHierarchy) && Time.unscaledTime >= _nextListenerSearch)
            {
                _nextListenerSearch = Time.unscaledTime + 1f;
                foreach (AudioListener candidate in Object.FindObjectsOfType<AudioListener>())
                    if (candidate.enabled && candidate.gameObject.activeInHierarchy) { _listener = candidate.transform; break; }
                if (_listener == null && Camera.main != null) _listener = Camera.main.transform;
            }
            return _listener != null ? Vector3.Distance(position, _listener.position) : 150f;
        }

        private void RefreshGunshotClips()
        {
            try { RefreshGunshotClipsCore(); }
            catch (Exception error) { WarnGunshotFailure(error); }
        }

        private static readonly string[] ShotPrefixes = { "utes_outdoor_close_0", "utes_outdoor_distant_0", "utes_outdoor_far_0" };

        private void RefreshGunshotClipsCore()
        {
            var shots = new[] { new List<AudioClip>(), new List<AudioClip>(), new List<AudioClip>() };
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (!ClipReady(clip)) continue;
                switch (clip.name)
                {
                    case "kord_outdoor_close_loop_tail": _gunTails[0] = clip; break;
                    case "utes_outdoor_distant_loop_tail": _gunTails[1] = clip; break;
                    case "utes_outdoor_far_loop_tail": _gunTails[2] = clip; break;
                    case "kord_outdoor_close_loop": _gunLoops[0] = clip; break;
                    case "utes_outdoor_distant_loop": _gunLoops[1] = clip; break;
                    case "utes_outdoor_far_loop": _gunLoops[2] = clip; break;
                    default:
                        // An EFT 1.0 bank's single shots: utes_outdoor_close_01 and so on.
                        for (int i = 0; i < ShotPrefixes.Length; i++)
                            if (clip.name.StartsWith(ShotPrefixes[i], StringComparison.Ordinal)) shots[i].Add(clip);
                        break;
                }
            }
            if (!(ClipReady(_gunLoops[0]) && ClipReady(_gunLoops[1]) && ClipReady(_gunLoops[2])) && shots[0].Count > 0 && shots[1].Count > 0 && shots[2].Count > 0)
            {
                _shotMode = true;
                _gunShots = new[] { shots[0].ToArray(), shots[1].ToArray(), shots[2].ToArray() };
            }
            if (HasGunshotAudio) Hh60Controller.Log?.LogInfo("[EscortBench] Gunshot uses already-loaded native NSV audio (" + (_shotMode ? "single shots" : "fire loop and echo") +
                "); no weapon bundle or synthetic audio created.");
        }

        private static bool HasClearance(GameObject aircraft, Vector3 position, Quaternion rotation,
            Collider[] overlaps, out string obstruction)
        {
            // Includes the verified HH60 16.57 x 5.83 x 20.68 m visual envelope,
            // rotor sweep, muzzle probes, and margin, even before HH60 is built.
            Bounds local = new Bounds(new Vector3(0f, 2.5f, 0f), new Vector3(20f, 11f, 26f));
            foreach (MeshFilter filter in aircraft.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) IncludeMeshBounds(ref local, aircraft.transform, filter.transform, filter.sharedMesh.bounds);
            foreach (SkinnedMeshRenderer renderer in aircraft.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (renderer.sharedMesh != null) IncludeMeshBounds(ref local, aircraft.transform, renderer.transform, renderer.localBounds);
            foreach (MeshCollider collider in aircraft.GetComponentsInChildren<MeshCollider>(true))
                if (collider.sharedMesh != null) IncludeMeshBounds(ref local, aircraft.transform, collider.transform, collider.sharedMesh.bounds);
            if (local.size.sqrMagnitude > 10000f || !Finite(local.center) || !Finite(local.size))
                throw new InvalidOperationException("[EscortBench] Unexpected aircraft bounds; refusing a placement with an invalid clearance envelope.");
            int count = Physics.OverlapBoxNonAlloc(position + rotation * local.center, local.extents,
                overlaps, rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count >= overlaps.Length)
            {
                obstruction = "world overlap buffer saturated";
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                Collider collider = overlaps[i];
                if (collider == null || collider.transform.IsChildOf(aircraft.transform)) continue;
                obstruction = collider.name;
                return false;
            }
            obstruction = string.Empty;
            return true;
        }

        private const float FlyInPathRadius = 12f;

        private static bool TryPlaceFlyIn(GameObject clone, Transform caller, Vector3 callerForward, float patrolHeight,
            float distance, Vector3? mark, Collider[] overlap, out string blocker)
        {
            blocker = string.Empty;
            var callerPoint = new FlightVector(caller.position.x, caller.position.y, caller.position.z);
            FlightVector? markPoint = mark.HasValue && Finite(mark.Value)
                ? new FlightVector(mark.Value.x, mark.Value.y, mark.Value.z) : (FlightVector?)null;
            float preferred = EscortArrivalMath.PreferredBearing(callerPoint, markPoint, Mathf.Atan2(callerForward.x, callerForward.z));
            Vector3 patrolPoint = caller.position + Vector3.up * patrolHeight;
            foreach (float bearing in EscortArrivalMath.CandidateBearings(preferred))
            {
                FlightVector start = EscortArrivalMath.StartPoint(callerPoint, bearing, distance);
                var position = new Vector3(start.X, start.Y, start.Z);
                float yaw = EscortArrivalMath.FacingYaw(bearing);
                Quaternion facing = Quaternion.LookRotation(new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), Vector3.up);
                if (!Finite(position) || !HasClearance(clone, position, facing, overlap, out blocker)) continue;
                if (!PathClear(clone, position, patrolPoint, out blocker)) continue;
                clone.transform.SetPositionAndRotation(position, facing);
                Hh60Controller.Log?.LogInfo("[EscortBench] Fly-in start " + Mathf.RoundToInt(EscortArrivalMath.ClampDistance(distance)) +
                    " m out at bearing " + Mathf.RoundToInt(Mathf.Repeat(bearing * Mathf.Rad2Deg, 360f)) +
                    (markPoint.HasValue ? " (over the marked point)." : "."));
                return true;
            }
            Hh60Controller.Log?.LogInfo("[EscortBench] No clear fly-in route on 8 bearings; using the nearby start. Last obstruction: " + blocker);
            return false;
        }

        // The straight route from the fly-in start to the patrol point must be
        // free for the whole flight envelope. The flight controller still checks every step.
        private static bool PathClear(GameObject aircraft, Vector3 from, Vector3 to, out string obstruction)
        {
            obstruction = string.Empty;
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (!Finite(delta) || distance < 1f) return true;
            var hits = new RaycastHit[64];
            int count = Physics.SphereCastNonAlloc(from, FlyInPathRadius, delta / distance, hits, distance,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count >= hits.Length)
            {
                obstruction = "fly-in route buffer saturated";
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null || collider.transform.IsChildOf(aircraft.transform)) continue;
                obstruction = "fly-in route: " + collider.name;
                return false;
            }
            return true;
        }

        private static void IncludeMeshBounds(ref Bounds result, Transform aircraft, Transform mesh, Bounds bounds)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 signs = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, signs);
                result.Encapsulate(aircraft.InverseTransformPoint(mesh.TransformPoint(point)));
            }
        }

        private static bool Finite(Vector3 vector) =>
            !float.IsNaN(vector.x) && !float.IsInfinity(vector.x) &&
            !float.IsNaN(vector.y) && !float.IsInfinity(vector.y) &&
            !float.IsNaN(vector.z) && !float.IsInfinity(vector.z);

        private static AudioSource RequiredLoop(GameObject aircraft, string objectName, string clipName)
        {
            AudioSource source = RequiredTransform(aircraft, objectName).GetComponent<AudioSource>();
            if (source == null || source.clip == null || source.clip.name != clipName)
                throw new InvalidOperationException("Expected original UH60 loop source: " + objectName + " / " + clipName);
            return source;
        }

        private static Transform RequiredTransform(GameObject aircraft, string name)
        {
            Transform result = null;
            foreach (Transform item in aircraft.GetComponentsInChildren<Transform>(true))
            {
                if (item.name != name) continue;
                if (result != null) throw new InvalidOperationException("Ambiguous escort transform: " + name);
                result = item;
            }
            if (result == null) throw new InvalidOperationException("Missing escort transform: " + name);
            return result;
        }

        private static AudioMixerGroup FindTechnicalMixer() => FindBetterAudioGroup("EnvTechnicalSoundsGroup");

        // A mixer group of the game's BetterAudio singleton, by field name (null if absent).
        private static AudioMixerGroup FindBetterAudioGroup(string name)
        {
            try
            {
                Type audio = AccessTools.TypeByName("BetterAudio");
                Type singleton = AccessTools.TypeByName("Comfort.Common.Singleton`1");
                if (audio == null || singleton == null) return null;
                Type closedSingleton = singleton.MakeGenericType(audio);
                const BindingFlags singletonFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                object instance = closedSingleton.GetProperty("Instance", singletonFlags)?.GetValue(null, null)
                    ?? closedSingleton.GetField("Instance", singletonFlags)?.GetValue(null);
                if (instance == null) return null;
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                return (audio.GetProperty(name, flags)?.GetValue(instance, null)
                    ?? audio.GetField(name, flags)?.GetValue(instance)) as AudioMixerGroup;
            }
            catch (Exception error)
            {
                Hh60Controller.Log?.LogWarning("[EscortBench] Native mixer lookup unavailable; original source routing retained: " + error.Message);
                return null;
            }
        }
    }
}
