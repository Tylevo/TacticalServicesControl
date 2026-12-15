using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Presentation only. The optional camera plugin listens before the first raid.
// Nothing in the service lifecycle waits on the director or its rendering.
public sealed class ServiceFilmSubject
{
	public enum Kind { Jet, Recon, Helicopter, Escort, Cargo, Crate, Hook, FultonPlane, FultonKit, Balloon, SuspendedBag, MortarScene }
	public static event Action<ServiceFilmSubject> Appeared;
	public static event Action<Transform, Vector3, float> GroundSound;

	// Notify the optional camera of an existing sound's scene time. Playback
	// must continue even if another mod has a broken listener.
	internal static void CueGround(Transform source, Vector3 emitter, float sceneTime)
	{
		try { GroundSound?.Invoke(source, emitter, sceneTime); }
		catch (Exception error) { FireSupportPlugin.LogSource?.LogWarning($"TSC ground camera skipped: {error.Message}"); }
	}

	internal static bool Listening => Appeared != null;
	public readonly Kind Type;
	public readonly Transform Root;
	public readonly Vector3? Scene;
	public readonly float Distance;
	public readonly float Height;
	public readonly float Expires;
	public readonly int Pass;

	private ServiceFilmSubject(Kind type, Transform root, float distance, Vector3? scene, float height, int pass)
	{
		Type = type;
		Root = root;
		Scene = scene;
		Distance = distance;
		Height = height;
		Pass = pass;
		Expires = type == Kind.MortarScene ? Time.time + 60f : float.PositiveInfinity;
	}

	internal static void Show(Kind type, Transform root, float distance, Vector3? scene = null, float height = 0f, int pass = 0)
	{
		if (Appeared == null || root == null) return;
		try { Appeared(new ServiceFilmSubject(type, root, distance, scene, height, pass)); }
		catch (Exception error) { FireSupportPlugin.LogSource?.LogWarning($"TSC camera skipped {type}: {error.Message}"); }
	}
}
