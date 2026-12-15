using UnityEngine;
using UnityEngine.UI;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The pickup can be disposed in the same frame as Fika takes ownership of the camera.
// Keep just the non-interactive black layer until the spectator camera has had a few frames.
internal sealed class FultonExitCover : MonoBehaviour
{
	internal Image Black;
	private float _start;
	private void OnEnable() => _start = Time.unscaledTime;
	private void Update()
	{
		float age = Time.unscaledTime - _start;
		if (Black == null || age >= .72f) { Destroy(gameObject); return; }
		Black.color = new Color(0, 0, 0, 1f - FultonAirborne.Smooth((age - .30f) / .42f));
	}
}
