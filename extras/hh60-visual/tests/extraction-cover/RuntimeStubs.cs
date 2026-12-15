using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using SamSWAT.FireSupport.ArysReloaded.Integration;

// Bounded orchestration doubles. This is not a Unity engine, Harmony patch,
// target-geometry, native ballistics or visual/audio integration test.
namespace UnityEngine
{
    public class Object
    {
        internal bool Destroyed;
        public static bool operator ==(Object a, Object b) =>
            (ReferenceEquals(a, null) || a.Destroyed) && (ReferenceEquals(b, null) || b.Destroyed) || ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !(a == b);
        public override bool Equals(object other) => ReferenceEquals(this, other);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        public static void Destroy(Object value)
        {
            if (value == null) return;
            if (value is GameObject game)
            {
                foreach (var child in game.transform.Children.ToArray()) Destroy(child.gameObject);
                game.transform.SetParent(null, false);
                foreach (var component in game.Components) component.Destroyed = true;
            }
            value.Destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public string name => gameObject.name;
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component => gameObject.GetComponentsInChildren<T>(includeInactive);
        public T GetComponent<T>() where T : Component => gameObject.Components.OfType<T>().FirstOrDefault(c => !c.Destroyed);
    }
    public class GameObject : Object
    {
        public readonly Transform transform;
        internal readonly List<Component> Components = new List<Component>();
        public string name;
        public bool activeSelf = true;
        public bool activeInHierarchy => !Destroyed && activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy);
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; Components.Add(transform); }
        public void SetActive(bool value) => activeSelf = value;
        public T AddComponent<T>() where T : Component, new() { var item = new T { gameObject = this }; Components.Add(item); return item; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component =>
            Components.OfType<T>().Concat(transform.Children.SelectMany(c => c.gameObject.GetComponentsInChildren<T>(inactive))).ToArray();
    }
    public sealed class Transform : Component
    {
        public Transform parent;
        internal readonly List<Transform> Children = new List<Transform>();
        public void SetParent(Transform value, bool worldPositionStays) { parent?.Children.Remove(this); parent = value; parent?.Children.Add(this); }
    }
    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator routine) { var c = new Coroutine { Routine = routine }; c.Running = routine.MoveNext(); return c; }
        public void StopCoroutine(Coroutine coroutine) { coroutine.Running = false; }
    }
    public sealed class Coroutine { internal IEnumerator Routine; internal bool Running; }
    public struct Vector3 { }
    public static class Mathf { public static float Max(float first, float second) => Math.Max(first, second); }
    public enum KeyCode { None, PageDown, PageUp, RightControl, W }
    public enum CursorLockMode { None, Locked }
    public static class Time { public static float time, deltaTime = .02f, timeScale = 1f; }
    public static class Cursor { public static bool visible; public static CursorLockMode lockState = CursorLockMode.Locked; }
    public static class Application { public static bool isFocused = true; }
    public static class Input
    {
        public static readonly HashSet<KeyCode> Held = new HashSet<KeyCode>();
        public static bool GetKey(KeyCode key) => Held.Contains(key);
    }
}
namespace EFT { public sealed class GameWorld { } public sealed class Player { } }
namespace SamSWAT.FireSupport.ArysReloaded.Integration
{
    internal static class EscortBridge
    {
        public static DedicatedCoverRoster<EFT.Player> Roster { get; } = new();
    }
}
namespace TscHh60Visual
{
    using UnityEngine;
    using EFT;

    public enum HelicopterModel { UH60, HH60 }
    internal enum FakeSupportType { Extract, PriorityExfil, Escort }
    internal sealed class FakeTimingSnapshot { public float SpeedMultiplier { get; set; } = 1f; }
    internal sealed class NativeAircraft : Component
    {
        internal FakeSupportType _requestSupportType = FakeSupportType.Extract;
        internal bool _allowLocalServicePoint = true;
        internal CancellationToken _cancellationToken = default;
        internal FakeTimingSnapshot _timingSnapshot = new FakeTimingSnapshot();
    }
    public sealed class VisualInstance : Component
    {
        internal bool HasFailed, RequestPinned;
        internal int PinCalls;
        internal void SetRequestPin(bool pinned) { PinCalls++; RequestPinned = pinned; }
    }
    internal sealed class TestLog
    {
        internal readonly List<string> Errors = new List<string>();
        public void LogInfo(object value) { }
        public void LogWarning(object value) { }
        public void LogError(object value) => Errors.Add(value.ToString());
    }
    public sealed partial class Hh60Controller : MonoBehaviour
    {
        internal const string MarkerName = "TSC_HH60_VISUAL";
        internal static TestLog Log = new TestLog();
        // The door gun settings' defaults (Hh60Controller.DoorGun.cs is not compiled here).
        internal static DoorGunSettings DoorGun = DoorGunSettings.Default;
        private static Hh60Controller _host;
        internal GameWorld Raid = new GameWorld();
        internal Player Caller = new Player();
        internal bool RaidValid = true;
        internal bool Automatic => _coverHasRequest;
        internal EscortBenchTargeting RightTargeting => _coverRightTargeting;
        internal EscortBurstController Burst(int gun) => _coverBursts[gun];
        internal int RoundsFired(int gun) => _coverRoundsFired[gun];
        internal bool Failed => _coverFailed;
        internal bool HasRuntime => _coverTargeting != null || _coverGuns != null || _coverBallistics != null || _coverPresentation != null;
        internal EscortBenchTargeting Targeting => _coverTargeting;
        internal EscortBenchBallistics Ballistics => _coverBallistics;
        internal EscortBenchAircraft Presentation => _coverPresentation;
        internal ExtractionGunVisuals Guns => _coverGuns;
        internal GameObject Point => _coverPoint;
        internal void Initialize() { _host = this; }
        internal void Inbound(NativeAircraft aircraft, bool visualOnly = false) =>
            BeginRequest(aircraft, aircraft._requestSupportType == FakeSupportType.Escort, aircraft._allowLocalServicePoint,
                visualOnly, aircraft._cancellationToken, aircraft._timingSnapshot.SpeedMultiplier, "flight");
        internal void CancelFlight(Component aircraft) => Cancel(aircraft);
        internal void Begin(Component aircraft, GameObject point, CancellationToken cancellation = default) => Arrive(aircraft, point, cancellation);
        internal void End(GameObject point) => Depart(point);
        internal void Tick(float dt = .02f) { Time.deltaTime = dt; Time.time += dt; TickExtractionCover(); }
        internal void Shutdown() => ShutdownExtractionCover();
        internal bool DedicatedClient;
        private static bool IsPickupPeer(bool asHost) => !asHost && _host.DedicatedClient;
        private static bool DedicatedPickupAvailable(bool asHost, out string reason)
        { reason = null; return IsPickupPeer(asHost) && _host.RaidValid; }
        private static bool TryGetPickupCaller(out GameWorld world, out Player player, out string reason)
        { world = _host.Raid; player = _host.Caller; reason = null; return _host.DedicatedClient && _host.RaidValid; }
        private bool TryGetLocalRaid(out GameWorld world, out Player player, out string reason)
        { world = Raid; player = Caller; reason = RaidValid ? null : "raid unavailable"; return RaidValid; }
        internal static Transform FindDescendant(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        partial void TickExtractionCover();
        partial void ShutdownExtractionCover();
    }

    internal sealed class ExtractionGunVisuals : IDisposable
    {
        internal const string MarkerName = "TSC_EXTRACTION_GUNS";
        internal static bool Ready = true;
        internal static int Created;
        internal bool Disposed;
        private readonly Transform _anchor;
        private GameObject _owned;
        internal ExtractionGunVisuals(Transform anchor) { _anchor = anchor; Created++; }
        internal bool TryPrepare(out string reason)
        {
            reason = Ready ? "ready" : "waiting";
            if (!Ready) return false;
            if (_owned == null) { _owned = new GameObject(MarkerName); _owned.transform.SetParent(_anchor, false); }
            return true;
        }
        public void Dispose() { Disposed = true; Object.Destroy(_owned); }
    }
    internal sealed class EscortBenchTargeting : IDisposable
    {
        internal static bool ThrowOnTick, AllowShot = true;
        internal static int Created;
        // Visible confirmed hostile for each independent gun (0 left, 1 right); null = none.
        internal static readonly string[] Targets = new string[2];
        internal bool Disposed;
        internal int Ticks, Suspends, Cycles, ShotRequests, AimSets, AimClears;
        internal int SelectedGunIndex;
        internal readonly int FixedGun;
        internal Transform SelectedBarrel;
        internal string Marker;
        internal float HullMotionSpeed;
        internal string EligibleTargetId { get; private set; }
        internal bool HasAim;
        internal string AimTarget;
        internal SuppressionOffset Aim;
        internal readonly System.Collections.Generic.List<SuppressionOffset> FiredOffsets = new System.Collections.Generic.List<SuppressionOffset>();
        internal readonly DedicatedCoverRoster<Player> Roster;
        internal EscortBenchTargeting(GameObject main, Player caller, EscortBenchBallistics ballistics, bool moving, int fixedGun, string marker, DedicatedCoverRoster<Player> roster)
        {
            Roster = roster;
            if (!moving || fixedGun < -1 || fixedGun > 1) throw new Exception("extraction targeting mode changed");
            Created++; SelectedBarrel = main.transform; Marker = marker; FixedGun = fixedGun;
            if (fixedGun >= 0) SelectedGunIndex = fixedGun;
        }
        internal void Tick(float dt)
        {
            Ticks++; if (ThrowOnTick) throw new Exception("injected targeting fault");
            EligibleTargetId = FixedGun >= 0 ? Targets[FixedGun] : null;
            if (HasAim && AimTarget != EligibleTargetId) ClearBurstAim();
        }
        internal void SetHullMotionSpeed(float speed) { HullMotionSpeed = speed; }
        internal float Spread;
        internal bool InBurst { get; set; }
        internal bool LastRefusalWasTracking { get; set; }
        internal static bool TrackingRefusal;
        internal void SetSpread(float spread) { Spread = spread; }
        internal void CycleGun() { Cycles++; SelectedGunIndex = 1 - SelectedGunIndex; }
        internal void Suspend(string reason) { Suspends++; EligibleTargetId = null; ClearBurstAim(); }
        internal bool TryGetFreeShot(out Vector3 origin, out Vector3 direction, out object ammo, out string reason)
        {
            if (FixedGun != -1) throw new Exception("an independent gun must not use the held-trigger shot");
            ShotRequests++; origin = default; direction = default; ammo = new object(); reason = AllowShot ? null : "blocked"; return AllowShot;
        }
        internal bool SetSuppressionAim(string targetId, SuppressionOffset offset, out string reason)
        {
            if (FixedGun < 0) throw new Exception("the manual gun must not take a suppression aim");
            reason = null;
            if (string.IsNullOrEmpty(targetId) || targetId != EligibleTargetId) { reason = "suppression target is no longer eligible"; return false; }
            if (!SuppressionAim.Allowed(offset)) throw new Exception("the plugin offered an offset that is not allowed");
            AimSets++; HasAim = true; AimTarget = targetId; Aim = offset; Walking = false; return true;
        }
        internal int WalkSets;
        internal bool Walking;
        internal readonly System.Collections.Generic.List<bool> FiredWalking = new System.Collections.Generic.List<bool>();
        // The burst of each fired round: the plugin clears the aim at each new burst.
        internal readonly System.Collections.Generic.List<int> FiredBurst = new System.Collections.Generic.List<int>();
        internal bool SetWalkAim(string targetId, SuppressionOffset offset, out string reason)
        {
            if (FixedGun < 0) throw new Exception("the manual gun must not take a walking aim");
            reason = null;
            if (string.IsNullOrEmpty(targetId) || targetId != EligibleTargetId) { reason = "walking aim target is no longer eligible"; return false; }
            if (!SuppressionAim.WalkAllowed(offset)) throw new Exception("the plugin offered a walking aim that is not allowed");
            WalkSets++; HasAim = true; AimTarget = targetId; Aim = offset; Walking = true; return true;
        }
        internal void ClearBurstAim() { AimClears++; HasAim = false; AimTarget = null; }
        internal bool TryGetSuppressionShot(string expectedTarget, out Vector3 origin, out Vector3 direction, out object ammo, out string reason)
        {
            if (FixedGun < 0) throw new Exception("the manual gun must not take a suppression shot");
            ShotRequests++; origin = default; direction = default; ammo = null; reason = null;
            LastRefusalWasTracking = false;
            if (TrackingRefusal) { LastRefusalWasTracking = true; reason = "tracking"; return false; }
            if (!AllowShot) { reason = "blocked"; return false; }
            if (!HasAim || expectedTarget == null || expectedTarget != AimTarget || expectedTarget != EligibleTargetId)
            { reason = "no suppression aim for this target"; return false; }
            ammo = new object(); FiredOffsets.Add(Aim); FiredWalking.Add(Walking); FiredBurst.Add(AimClears); return true;
        }
        public void Dispose() { Disposed = true; }
    }
    internal sealed class EscortBenchBallistics : IDisposable
    {
        internal static int TotalRounds;
        internal static bool AllowFire = true;
        internal bool Disposed;
        internal readonly Player Owner;
        internal int Rounds;
        internal EscortBenchBallistics(Player caller) { Owner = caller; }
        internal bool Fire(Vector3 origin, Vector3 direction, string target, object ammo)
        {
            if (Disposed) throw new Exception("disposed ballistics used");
            if (target != null) throw new Exception("manual free shot must retain optional target");
            if (!AllowFire) return false;
            Rounds++; TotalRounds++; return true;
        }
        public void Dispose() { Disposed = true; }
    }
    internal sealed class EscortBenchAircraft : IDisposable
    {
        internal static int ActiveLoads;
        internal bool Disposed, WeaponsOnly;
        internal int Ticks, Flashes, Sounds;
        internal readonly GameObject NativeAircraft;
        internal readonly string Marker;
        internal EscortBenchAircraft(GameObject aircraft, bool weaponsOnly, string gunMarkerName)
        { NativeAircraft = aircraft; WeaponsOnly = weaponsOnly; Marker = gunMarkerName; }
        internal void Tick(float dt) { Ticks++; }
        internal IEnumerator LoadGunshotAudio(Func<bool> current) => Load(current);
        internal IEnumerator LoadMuzzleFlash(Func<bool> current) => Load(current);
        private IEnumerator Load(Func<bool> current)
        {
            ActiveLoads++;
            try { while (current()) yield return null; }
            finally { ActiveLoads--; }
        }
        internal void PlayMuzzleFlash(Transform barrel, Vector3 origin, Vector3 direction) { Flashes++; }
        internal void PlayGunshot(Vector3 origin) { Sounds++; }
        internal readonly int[] GunSounds = new int[3];
        internal void PlayGunshot(Vector3 origin, int gun) { Sounds++; GunSounds[gun < 0 || gun > 1 ? 2 : gun]++; }
        public void Dispose() { Disposed = true; }
    }
}
