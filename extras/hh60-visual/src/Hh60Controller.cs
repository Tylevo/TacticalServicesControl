using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TscHh60Visual
{
    public enum HelicopterModel { UH60, HH60 }

    public sealed partial class Hh60Controller : MonoBehaviour
    {
        internal const string MarkerName = "TSC_HH60_VISUAL";
        internal static ManualLogSource Log;
        internal static string ScenePath;
        private static Hh60Controller _host;
        private static readonly HashSet<VisualInstance> Instances = new HashSet<VisualInstance>();
        internal static bool IsReady => _host != null;
        partial void TickExtractionCover();
        partial void ShutdownExtractionCover();

        internal void Initialize(string directory, ManualLogSource logger)
        {
            Log = logger;
            ScenePath = Path.Combine(directory, "assets", "content", "vehicles", "hh60", "scene.json");
            if (!File.Exists(ScenePath))
            {
                Log.LogWarning("Covered pickup unavailable. Missing HH-60 scene at " + ScenePath);
                return;
            }
            _host = this;
        }

        private void Update()
        {
            if (_host != this) return;
            EscortBenchBallistics.TickObservers();
            TickExtractionCover();
        }

        internal static void Register(VisualInstance visual) { Instances.Add(visual); }
        internal static void Unregister(VisualInstance visual) { Instances.Remove(visual); }

        internal static Coroutine StartHostCoroutine(IEnumerator routine)
        {
            if (_host == null) throw new InvalidOperationException("HH-60 controller unavailable.");
            return _host.StartCoroutine(routine);
        }
        internal static void StopHostCoroutine(Coroutine routine)
        {
            if (_host != null && routine != null) _host.StopCoroutine(routine);
        }

        internal static void Attach(Component aircraft)
        {
            if (!IsReady || aircraft == null) return;
            VisualInstance visual = null;
            try
            {
                var anchor = FindDescendant(aircraft.transform, "b_vhc_main");
                if (anchor == null) throw new InvalidDataException("Original TSC b_vhc_main anchor missing.");
                visual = aircraft.GetComponent<VisualInstance>();
                if (visual == null)
                {
                    visual = aircraft.gameObject.AddComponent<VisualInstance>();
                    visual.Initialize(aircraft.transform, anchor, ScenePath);
                }
                visual.SetRequestPin(false);
            }
            catch (Exception error)
            {
                if (visual != null) { visual.AbortAndRestore(); Destroy(visual); }
                Log.LogError("HH60 setup failed; original TSC visual retained: " + error);
            }
        }

        internal static Transform FindDescendant(Transform root, string name)
        {
            foreach (var item in root.GetComponentsInChildren<Transform>(true)) if (item.name == name) return item;
            return null;
        }

        internal static Shader FindNativeShader(string name)
        {
            var finder = AccessTools.TypeByName("ShadersFinder");
            var find = finder == null ? null : AccessTools.Method(finder, "Find", new[] { typeof(string) });
            try
            {
                var shader = find?.Invoke(null, new object[] { name }) as Shader;
                if (shader != null && shader.name == name && shader.isSupported) return shader;
            }
            catch (Exception e) { Log.LogWarning("ShadersFinder failed for " + name + ": " + e.GetBaseException().Message); }
            var fallback = Shader.Find(name);
            return fallback != null && fallback.name == name && fallback.isSupported ? fallback : null;
        }

        private void OnDestroy()
        {
            if (_host != this) return;
            ShutdownExtractionCover();
            EscortBenchBallistics.ShutdownObservers();
            foreach (var visual in Instances.ToArray())
                if (visual != null) { visual.AbortAndRestore(); Destroy(visual); }
            Instances.Clear();
            SharedResources.Shutdown();
            _host = null;
        }
    }

    // One owner per original TSC aircraft. Objects are constructed under an inactive
    // marker. Original renderers are untouched until the complete replacement is ready.
    public sealed class VisualInstance : MonoBehaviour
    {
        private readonly List<OriginalRenderer> _original = new List<OriginalRenderer>();
        private readonly List<RotorBinding> _rotors = new List<RotorBinding>();
        private GameObject _visual;
        private Transform _aircraft, _anchor;
        private string _scenePath;
        private bool _committed, _ready, _failed, _building, _showRequested, _cleaning;
        private Coroutine _build;
        internal bool IsReady => _ready;
        internal bool HasFailed => _failed;

        internal void Initialize(Transform aircraft, Transform anchor, string scenePath)
        {
            _aircraft = aircraft;
            _anchor = anchor;
            _scenePath = scenePath;
            Hh60Controller.Register(this);
        }

        internal void SetRequestPin(bool covered)
        {
            _showRequested = covered;
            if (!_showRequested) { Hide(); return; }
            if (_ready) { Show(); return; }
            if (_building || _failed) return;
            _building = true;
            var routine = Hh60Controller.StartHostCoroutine(RunBuild(Build(_aircraft, _anchor, _scenePath)));
            // StartCoroutine may finish or fail before returning its handle.
            if (_building) _build = routine;
        }

        private IEnumerator RunBuild(IEnumerator build)
        {
            while (true)
            {
                object current = null;
                bool moved = false;
                Exception failure = null;
                try { moved = build.MoveNext(); if (moved) current = build.Current; }
                catch (Exception error) { failure = error; }
                if (failure != null)
                {
                    // Do not stop this currently-executing coroutine from inside itself.
                    _building = false; _build = null; AbortAndRestore();
                    Hh60Controller.Log.LogError("HH60 visual build rejected; original model restored: " + failure);
                    yield break;
                }
                if (!moved) { _building = false; _build = null; yield break; }
                yield return current;
            }
        }

        private IEnumerator Build(Transform aircraft, Transform anchor, string scenePath)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            SharedResources.Request(scenePath);
            while (SharedResources.Current == null)
            {
                if (SharedResources.Failure != null) throw new InvalidOperationException("Shared HH60 resource cache unavailable.", SharedResources.Failure);
                if (aircraft == null || anchor == null) throw new InvalidOperationException("Original TSC aircraft was destroyed while waiting for shared assets.");
                yield return null;
            }
            var cache = SharedResources.Current;
            var scene = cache.Scene;
            var meshes = cache.Meshes;
            var materials = cache.Materials;
            if (Hh60Controller.FindDescendant(aircraft, Hh60Controller.MarkerName) != null) throw new InvalidDataException("Duplicate HH60 visual marker.");

            // Capture the actual flags without changing enabled, LODGroup state, collider,
            // Animator, audio, transforms or service triggers on any original object.
            foreach (var renderer in aircraft.GetComponentsInChildren<Renderer>(true))
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                    _original.Add(new OriginalRenderer { Renderer = renderer, ForceOff = renderer.forceRenderingOff });
            if (_original.Count == 0) throw new InvalidDataException("Original TSC model has no renderers.");
            // Borrow the already-loaded, working UH60 glass material without cloning or
            // mutating it. Keep its actual shader, blending, textures, reflection bindings
            // and runtime material updates instead of rebuilding the donor EFT/Glass.
            var windowIds = new HashSet<string>(scene.materials
                .Where(data => GlassMaterialPolicy.IsHh60Window(data.id, data.name))
                .Select(data => data.id), StringComparer.Ordinal);
            if (windowIds.Count != 1) throw new InvalidDataException("Expected exactly one HH60 aircraft window material.");
            var nativeGlass = FindOriginalGlass();
            int glassSlots = 0;
            _visual = new GameObject(Hh60Controller.MarkerName);
            _visual.SetActive(false);
            _visual.transform.SetParent(anchor, false);
            _visual.layer = anchor.gameObject.layer;
            var nodes = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var data in scene.nodes)
            {
                var node = new GameObject(data.name);
                node.layer = anchor.gameObject.layer;
                node.transform.SetParent(_visual.transform, false);
                nodes.Add(data.id, node.transform);
            }
            foreach (var data in scene.nodes)
            {
                var node = nodes[data.id];
                node.SetParent(string.IsNullOrEmpty(data.parent) ? _visual.transform : nodes[data.parent], false);
                node.localPosition = Vector(data.position);
                node.localRotation = new Quaternion(data.rotation[0], data.rotation[1], data.rotation[2], data.rotation[3]);
                node.localScale = Vector(data.scale);
            }
            yield return null;

            foreach (var data in scene.renderers)
            {
                var node = nodes[data.node];
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[data.mesh];
                var renderer = node.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = data.materials
                    .Select(id => windowIds.Contains(id) ? nativeGlass.Material : materials[id]).ToArray();
                renderer.enabled = data.enabled;
                renderer.shadowCastingMode = (ShadowCastingMode)data.shadowCastingMode;
                renderer.receiveShadows = data.receiveShadows;
                // Door meshes contain both glass and metal: only replace the glass slot.
                for (int slot = 0; slot < data.materials.Length; slot++)
                    if (windowIds.Contains(data.materials[slot]))
                    {
                        var properties = new MaterialPropertyBlock();
                        nativeGlass.Renderer.GetPropertyBlock(properties, nativeGlass.Slot);
                        if (properties.isEmpty) nativeGlass.Renderer.GetPropertyBlock(properties);
                        if (!properties.isEmpty) renderer.SetPropertyBlock(properties, slot);
                        glassSlots++;
                    }
            }
            if (glassSlots != 3) throw new InvalidDataException("Expected cockpit and both rear-door glass slots; found " + glassSlots);
            AddRotor(aircraft, "b_vhc_rotor", "helicopter_top_rotor");
            AddRotor(aircraft, "b_vhc_rotor_tail", "helicopter_tail_rotor");
            if (_rotors.Count != 2) throw new InvalidDataException("Required main/tail rotor bridge targets missing.");
            // Finish hidden if the player switched back while construction was running.
            // The cached visual can then be shown again without rebuilding it.
            _ready = true;
            if (_showRequested) Show();
            Hh60Controller.Log.LogInfo("HH60 native glass bound: " + glassSlots + " aircraft window slots -> "
                + nativeGlass.Material.name + "; shader=" + nativeGlass.Material.shader.name
                + "; renderQueue=" + nativeGlass.Material.renderQueue
                + ". Original shared material reused unchanged; crew optics and door metal unchanged.");
            Hh60Controller.Log.LogInfo("HH60 appearance ready: " + scene.renderers.Length + " renderers, " + scene.materials.Length + " materials, " + (scene.crew?.Length ?? 0) + " baked crew, 2 rotor bridges; constructed in " + timer.ElapsedMilliseconds + " ms. Original TSC services/colliders/Animator untouched.");
        }

        private static Vector3 Vector(float[] v) { return new Vector3(v[0], v[1], v[2]); }

        private OriginalGlass FindOriginalGlass()
        {
            var rejected = new List<string>();
            foreach (var original in _original)
            {
                var renderer = original.Renderer;
                if (renderer == null) continue;
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var material = materials[slot];
                    if (material == null) continue;
                    var shader = material.shader;
                    if (shader != null && shader.isSupported
                        && GlassMaterialPolicy.IsOriginalGlass(material.name, shader.name))
                        return new OriginalGlass { Renderer = renderer, Material = material, Slot = slot };
                    if (GlassMaterialPolicy.IsOriginalGlassName(material.name) && rejected.Count < 4)
                        rejected.Add(material.name + " [" + (shader == null ? "no shader"
                            : shader.name + (shader.isSupported ? "" : ", not supported")) + "]");
                }
            }
            // Fail before the atomic visual commit. Do not silently use opaque blue glass.
            throw new InvalidDataException("Verified original UH60 glass material unavailable; retain original aircraft. "
                + (rejected.Count == 0 ? "The original model has no UH60 glass material."
                    : "Found with an unknown shader: " + string.Join("; ", rejected.ToArray()) + "."));
        }

        private void AddRotor(Transform aircraft, string sourceName, string targetName)
        {
            var source = Hh60Controller.FindDescendant(aircraft, sourceName);
            var target = Hh60Controller.FindDescendant(_visual.transform, targetName);
            if (source == null || target == null || target.IsChildOf(source)) return;
            _rotors.Add(new RotorBinding { Source = source, Target = target, SourceRestInverse = Quaternion.Inverse(source.localRotation), TargetRest = target.localRotation });
        }

        private void LateUpdate()
        {
            if (!_committed) return;
            foreach (var entry in _original) if (entry.Renderer != null) entry.Renderer.forceRenderingOff = true;
            SyncRotors();
        }

        private void SyncRotors()
        {
            foreach (var binding in _rotors)
            {
                if (binding.Source == null || binding.Target == null || binding.Source.parent == null || binding.Target.parent == null) continue;
                var basis = Quaternion.Inverse(binding.Target.parent.rotation) * binding.Source.parent.rotation;
                var delta = binding.Source.localRotation * binding.SourceRestInverse;
                binding.Target.localRotation = basis * delta * Quaternion.Inverse(basis) * binding.TargetRest;
            }
        }

        private void Show()
        {
            if (_committed || !_ready || _visual == null) return;
            // Capture each renderer's current flag on every transition, so other
            // visual settings changed while the original was visible are preserved.
            foreach (var entry in _original)
                if (entry.Renderer != null)
                {
                    entry.ForceOff = entry.Renderer.forceRenderingOff;
                    entry.Renderer.forceRenderingOff = true;
                }
            SyncRotors();
            _visual.SetActive(true);
            _committed = true;
        }

        private void Hide()
        {
            if (_visual != null) _visual.SetActive(false);
            if (!_committed) return;
            foreach (var entry in _original)
                if (entry.Renderer != null) entry.Renderer.forceRenderingOff = entry.ForceOff;
            _committed = false;
        }

        internal void AbortAndRestore()
        {
            if (_cleaning) return;
            _cleaning = true;
            if (_build != null) { Hh60Controller.StopHostCoroutine(_build); _build = null; }
            _building = false;
            Hide();
            if (_visual != null) { _visual.SetActive(false); Destroy(_visual); _visual = null; }
            _original.Clear(); _rotors.Clear();
            _ready = false; _failed = true;
            _cleaning = false;
        }

        private void OnDestroy() { AbortAndRestore(); Hh60Controller.Unregister(this); }
        private sealed class OriginalRenderer { public Renderer Renderer; public bool ForceOff; }
        private sealed class OriginalGlass { public Renderer Renderer; public Material Material; public int Slot; }
        private sealed class RotorBinding { public Transform Source, Target; public Quaternion SourceRestInverse, TargetRest; }
    }
}
