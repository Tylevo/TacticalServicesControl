using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TscHh60Visual
{
    // Escort lights: a nose searchlight with a visible beam, a red cabin light,
    // two red beacons, a white tail strobe and red/green position lights.
    // Visual only: no colliders, no physics queries, no network. The escort
    // test turns off the original UH-60 lights, so these are its only lights.
    internal sealed class EscortLights : IDisposable
    {
        // Points in the HH-60 "helicopter_root" frame (+X left, +Y nose, +Z up),
        // measured from the payload fuselage meshes (nose skin, cabin interior,
        // cabin roof, belly, stabilator tips and the tail fin).
        internal static readonly Vector3 SearchlightPoint = new Vector3(0f, 6.35f, 0.5f);
        internal static readonly Vector3 CabinPoint = new Vector3(0f, 2.8f, 2.9f);
        internal static readonly Vector3 TopBeaconPoint = new Vector3(0f, -1.0f, 3.38f);
        internal static readonly Vector3 BottomBeaconPoint = new Vector3(0f, 1.0f, 0.42f);
        internal static readonly Vector3 LeftPositionPoint = new Vector3(2.47f, -7.96f, 1.94f);
        internal static readonly Vector3 RightPositionPoint = new Vector3(-2.47f, -7.96f, 1.94f);
        internal static readonly Vector3 TailPoint = new Vector3(0f, -9.36f, 3.95f);

        internal const float BeamLength = 75f;
        internal const float SpotAngle = 13f;
        internal const float SearchIntensity = 4f, SearchRange = 170f;
        internal const float CabinIntensity = 1.2f, CabinRange = 3.5f;
        private const float TargetSlewDegreesPerSecond = 85f;
        private static readonly Color SearchColor = new Color(1f, 0.96f, 0.86f, 1f);
        private static readonly Color BeamColor = new Color(1f, 0.96f, 0.86f, 0.16f);
        private static readonly Color CabinColor = new Color(1f, 0.12f, 0.07f, 1f);
        private static readonly Color BeaconColor = new Color(1f, 0.08f, 0.04f, 1f);
        private static readonly Color LeftColor = new Color(1f, 0.1f, 0.06f, 1f);
        private static readonly Color RightColor = new Color(0.15f, 1f, 0.3f, 1f);
        private static readonly Color StrobeColor = new Color(1f, 1f, 1f, 1f);
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly Transform _model;
        private readonly GameObject _root;
        private readonly List<Object> _owned = new List<Object>();
        private readonly Transform _searchPivot;
        private readonly Light _search, _cabin;
        private readonly Renderer _beam;
        private readonly Glow _topBeacon, _bottomBeacon, _left, _right, _tail;
        private FlightVector _aim = EscortLightingMath.DefaultAim();
        private bool _disposed;

        internal string Description { get; }

        private sealed class Glow
        {
            public Transform Transform;
            public Renderer Renderer;
            public Light Light;
            public float BaseSize, LightIntensity;
        }

        internal EscortLights(Transform model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _root = new GameObject("TSC escort lights");
            _owned.Add(_root);
            try
            {
                _root.layer = model.gameObject.layer;
                _root.transform.SetParent(model, false);
                Material glowMaterial = CreateAdditiveMaterial("TSC escort light glow");
                Material beamMaterial = CreateAdditiveMaterial("TSC escort searchlight beam");
                Mesh glowMesh = glowMaterial == null ? null : Own(CreateGlowMesh());

                _searchPivot = Child("Searchlight", SearchlightPoint);
                _search = AddLight(_searchPivot.gameObject, LightType.Spot, SearchColor, SearchRange);
                _search.spotAngle = SpotAngle;
                _search.renderMode = LightRenderMode.ForcePixel;
                if (beamMaterial != null)
                {
                    beamMaterial.SetColor(ColorId, BeamColor);
                    var beam = new GameObject("Searchlight beam");
                    beam.layer = _root.layer;
                    beam.transform.SetParent(_searchPivot, false);
                    beam.AddComponent<MeshFilter>().sharedMesh = Own(CreateBeamMesh(BeamLength,
                        BeamLength * Mathf.Tan(SpotAngle * 0.45f * Mathf.Deg2Rad)));
                    _beam = beam.AddComponent<MeshRenderer>();
                    _beam.sharedMaterial = beamMaterial;
                    Quiet(_beam);
                }

                _cabin = AddLight(Child("Cabin light", CabinPoint).gameObject, LightType.Point, CabinColor, CabinRange);
                _cabin.renderMode = LightRenderMode.ForcePixel;
                _topBeacon = CreateGlow("Top beacon", TopBeaconPoint, BeaconColor, 0.24f, 2.5f, 6f, glowMesh, glowMaterial);
                _bottomBeacon = CreateGlow("Bottom beacon", BottomBeaconPoint, BeaconColor, 0.24f, 2.5f, 6f, glowMesh, glowMaterial);
                _left = CreateGlow("Left position light", LeftPositionPoint, LeftColor, 0.15f, 0.8f, 2.5f, glowMesh, glowMaterial);
                _right = CreateGlow("Right position light", RightPositionPoint, RightColor, 0.15f, 0.8f, 2.5f, glowMesh, glowMaterial);
                _tail = CreateGlow("Tail strobe", TailPoint, StrobeColor, 0.22f, 5f, 10f, glowMesh, glowMaterial);
                AimSearchlight(_aim);
                SetAll(false);
                Description = "Escort lights ready: searchlight " + (_beam != null ? "with beam" : "without beam (shader unavailable)") +
                    ", cabin light, 2 beacons, tail strobe, 2 position lights" + (glowMaterial != null ? " with glow markers." : "; glow markers unavailable.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // target: the gunners' aim point, if any. sweepCenter: the caller. The
        // three switches come from the F12 modes after the night check.
        internal void Tick(float dt, double time, Vector3? target, Vector3 sweepCenter,
            bool searchlight, bool cabin, bool navigation, Vector3? viewer)
        {
            if (_disposed || _root == null || _model == null) return;
            if (!_root.activeInHierarchy) return;
            Enable(_search, searchlight);
            if (_beam != null) _beam.enabled = searchlight;
            if (searchlight)
            {
                _search.intensity = SearchIntensity;
                Quaternion frame = AircraftFrame();
                Vector3 point = target ?? sweepCenter + ToUnity(EscortLightingMath.SweepOffset(time));
                Vector3 wanted = Quaternion.Inverse(frame) * (point - _searchPivot.position);
                FlightVector clamped = EscortLightingMath.ClampToMount(new FlightVector(wanted.x, wanted.y, wanted.z));
                _aim = EscortLightingMath.Slew(_aim, clamped,
                    target.HasValue ? TargetSlewDegreesPerSecond : EscortLightingMath.SlewDegreesPerSecond, dt);
                AimSearchlight(_aim);
            }
            Enable(_cabin, cabin);
            if (cabin) _cabin.intensity = CabinIntensity;
            Vector3 eye = viewer ?? sweepCenter;
            UpdateGlow(_topBeacon, navigation, EscortLightingMath.Beacon(time, 0f), eye);
            UpdateGlow(_bottomBeacon, navigation, EscortLightingMath.Beacon(time, 0.5f), eye);
            UpdateGlow(_left, navigation, 1f, eye);
            UpdateGlow(_right, navigation, 1f, eye);
            UpdateGlow(_tail, navigation, EscortLightingMath.Strobe(time), eye);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                var owned = _owned[i];
                if (owned == null) continue;
                if (owned is GameObject game) game.SetActive(false);
                Object.Destroy(owned);
            }
            _owned.Clear();
        }

        // The model frame has +Y at the nose and +Z up. The result has +Z at the
        // nose, +Y up and +X right, so it does not depend on the root's axes.
        private Quaternion AircraftFrame()
        {
            Vector3 nose = _model.TransformDirection(new Vector3(0f, 1f, 0f));
            Vector3 up = _model.TransformDirection(new Vector3(0f, 0f, 1f));
            if (nose.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f) return _model.rotation;
            return Quaternion.LookRotation(nose, up);
        }

        private void AimSearchlight(FlightVector local)
        {
            Quaternion frame = AircraftFrame();
            Vector3 world = frame * ToUnity(local);
            if (world.sqrMagnitude < 1e-6f) return;
            _searchPivot.rotation = Quaternion.LookRotation(world, frame * Vector3.up);
        }

        private void UpdateGlow(Glow glow, bool on, float brightness, Vector3 viewer)
        {
            if (glow == null) return;
            bool lit = on && brightness > 0f;
            Enable(glow.Light, lit);
            if (lit) glow.Light.intensity = glow.LightIntensity * brightness;
            if (glow.Renderer == null) return;
            glow.Renderer.enabled = lit;
            if (!lit) return;
            float size = EscortLightingMath.GlowSize((glow.Transform.position - viewer).magnitude, glow.BaseSize);
            glow.Transform.localScale = new Vector3(size, size, size);
        }

        private void SetAll(bool on)
        {
            Enable(_search, on);
            if (_beam != null) _beam.enabled = on;
            Enable(_cabin, on);
            foreach (var glow in new[] { _topBeacon, _bottomBeacon, _left, _right, _tail })
            {
                if (glow == null) continue;
                Enable(glow.Light, on);
                if (glow.Renderer != null) glow.Renderer.enabled = on;
            }
        }

        private Transform Child(string name, Vector3 point)
        {
            var child = new GameObject(name);
            child.layer = _root.layer;
            child.transform.SetParent(_root.transform, false);
            child.transform.localPosition = point;
            return child.transform;
        }

        private Glow CreateGlow(string name, Vector3 point, Color color, float baseSize, float intensity, float range,
            Mesh mesh, Material material)
        {
            var transform = Child(name, point);
            var glow = new Glow
            {
                Transform = transform,
                BaseSize = baseSize,
                LightIntensity = intensity,
                Light = AddLight(transform.gameObject, LightType.Point, color, range)
            };
            if (mesh != null && material != null)
            {
                transform.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = transform.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                var block = new MaterialPropertyBlock();
                block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(block);
                Quiet(renderer);
                glow.Renderer = renderer;
                transform.localScale = new Vector3(baseSize, baseSize, baseSize);
            }
            return glow;
        }

        private static Light AddLight(GameObject owner, LightType type, Color color, float range)
        {
            var light = owner.AddComponent<Light>();
            light.type = type;
            light.color = color;
            light.range = range;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        private static void Enable(Behaviour behaviour, bool on)
        {
            if (behaviour != null && behaviour.enabled != on) behaviour.enabled = on;
        }

        private static void Quiet(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
        }

        private Material CreateAdditiveMaterial(string name)
        {
            Shader shader = Hh60Controller.FindNativeShader("Hidden/Internal-Colored");
            if (shader == null) return null;
            var material = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.One);
            material.SetInt("_Cull", (int)CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            material.renderQueue = 3100;
            return Own(material);
        }

        private T Own<T>(T value) where T : Object
        {
            if (value != null) _owned.Add(value);
            return value;
        }

        // Open cone along +Z, bright at the lamp and clear at the far end.
        internal static Mesh CreateBeamMesh(float length, float endRadius)
        {
            const int segments = 24;
            const float startRadius = 0.14f, startOffset = 0.25f;
            var vertices = new Vector3[segments * 2];
            var colors = new Color[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                vertices[i] = new Vector3(cos * startRadius, sin * startRadius, startOffset);
                vertices[segments + i] = new Vector3(cos * endRadius, sin * endRadius, length);
                colors[i] = new Color(1f, 1f, 1f, 1f);
                colors[segments + i] = new Color(1f, 1f, 1f, 0f);
                int next = (i + 1) % segments, t = i * 6;
                triangles[t] = i; triangles[t + 1] = segments + i; triangles[t + 2] = segments + next;
                triangles[t + 3] = i; triangles[t + 4] = segments + next; triangles[t + 5] = next;
            }
            var mesh = new Mesh { name = "TSC escort searchlight beam" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Unit-diameter icosahedron for the light glow markers.
        internal static Mesh CreateGlowMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var raw = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            var vertices = new Vector3[raw.Length];
            var colors = new Color[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                vertices[i] = raw[i].normalized * 0.5f;
                colors[i] = new Color(1f, 1f, 1f, 1f);
            }
            var mesh = new Mesh { name = "TSC escort light glow" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = new[]
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 ToUnity(FlightVector value) => new Vector3(value.X, value.Y, value.Z);
    }
}
