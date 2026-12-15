using Comfort.Common;
using EFT;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// What the player feels on the line: at the snatch a hard jolt, a radial blur (EFT's own camera
/// effect, borrowed for a moment and handed back to EFT's pain and dehydration effects as they
/// then stand) and the view darkening at the edges; under load during the tow a
/// lighter darkening; the wind roaring louder with the speed through the air (a synthesised loop);
/// and the fade to black as the winch reaches the hatch, which is not cosmetic: the raid ends, or a
/// development run sets the player down, behind it. EFT's extraction countdown, while it runs, is
/// kept above the black so it can be read as it runs out. Everything but the fade follows the
/// "Snatch and tow effects" setting. Cosmetic parts never throw.
/// </summary>
internal sealed class FultonRideEffects : IDisposable
{
	private const float SnatchBlurSeconds = 1.1f;
	private const float SnatchBlurAmount = .32f;
	private Player _rider;
	private float _windTarget, _dark;
	private bool _windFailed;
	/// <summary>Air speed at which the wind roar is at full level.</summary>
	private const float FullWindSpeed = 55f;

	private readonly bool _cosmetic;
	private GameObject _overlay;
	private GameObject _fadeRoot;
	private Image _vignette;
	private Image _black;
	private Texture2D _vignetteTexture;
	private Sprite _vignetteSprite;
	private AudioSource _wind;
	private static readonly FieldInfo s_effectAccumulators = AccessTools.Field(typeof(EffectsController), "_effectAccumulators");

	private CC_RadialBlur _blur;
	/// <summary>EFT's own driver of the blur (pain, dehydration): whether it wants the blur on is read from it.</summary>
	private EffectsController.EffectAccumulator _blurAccumulator;
	private bool _blurWasEnabled;
	private float _blurWasAmount;
	private float _snatchAge = -1f;
	private float _load;
	private float _airSpeed;
	private float _fade;
	private float _windVolume;

	private FultonRideEffects(bool cosmetic)
	{
		_cosmetic = cosmetic;
	}

	/// <summary>The effects, their overlay parented to <paramref name="parent"/> (the pickup), so raid teardown removes it with the pickup.</summary>
	public static FultonRideEffects Create(Transform parent)
	{
		var effects = new FultonRideEffects(FultonSettings.RideEffects?.Value ?? true);
		try
		{
			effects.BuildOverlay(parent);
			// Generate the loop before the first airborne frame.
			if (effects._cosmetic) FultonSounds.PrepareWind();
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton screen overlay unavailable: {ex.Message}");
		}

		return effects;
	}

	/// <summary>Black over the view (0 to 1): the winch reaching the hatch, the set-down after it.</summary>
	public float Fade
	{
		get => _fade;
		set => _fade = Mathf.Clamp01(value);
	}

	/// <summary>The line snatches taut: jolt, blur and a dark flash at the edges.</summary>
	public void Snatch(Player player)
	{
		if (!_cosmetic)
		{
			return;
		}

		_rider = player;
		_snatchAge = 0f;
		try
		{
			player?.ProceduralWeaponAnimation?.ForceReact?.HardShake(1.6f);
		}
		catch (Exception)
		{
		}

		if (player != null && player.IsYourPlayer && player.PointOfView == EPointOfView.FirstPerson)
		{
			// A new OnRenderImage pass can bypass EFT's final upscale and flip the scene.
			// Only use the radial effect already in the camera stack.
			TakeBlur();
		}
	}

	/// <summary>The line's pull on the player, 0 to 1 of the planned maximum.</summary>
	public void SetLoad(float load01) => _load = Mathf.Clamp01(load01);

	/// <summary>The player's speed through the air (m/s); 0 stops the wind.</summary>
	public void SetAirSpeed(float speed) => _airSpeed = Mathf.Max(0f, speed);

	/// <summary>Once a frame, after EFT's own camera effects have updated (call from LateUpdate).</summary>
	public void Tick(float dt)
	{
		bool firstPerson = _cosmetic && _rider != null && _rider.IsYourPlayer &&
			_rider.PointOfView == EPointOfView.FirstPerson;
		FultonAirborne.Pressure(_snatchAge, _airSpeed, _load, out float dark, out _windTarget);
		float response = 1f - Mathf.Exp(-dt * (dark > _dark ? 29f : 7f));
		_dark = Mathf.Lerp(_dark, firstPerson ? dark : 0f, response);
		float snatch = 0f;
		if (_snatchAge >= 0f)
		{
			_snatchAge += dt;
			snatch = _snatchAge < 0.06f ? _snatchAge / 0.06f : Mathf.Exp(-(_snatchAge - 0.06f) / 0.35f);
			if (_snatchAge > SnatchBlurSeconds || !firstPerson)
			{
				_snatchAge = -1f;
				ReleaseBlur();
			}
		}

		try
		{
			if (_blur != null && _snatchAge >= 0f)
			{
				// EFT's controller sets its own amount in Update while it wants the blur (pain); this
				// runs after it, adding the snatch for this frame's render.
				float own = EftWantsBlur ? _blur.amount : 0f;
				_blur.enabled = true;
				_blur.amount = Mathf.Max(own, SnatchBlurAmount * snatch);
			}
		}
		catch (Exception)
		{
			_blur = null;
		}

		if (_vignette != null)
		{
			_vignette.color = new Color(0f, 0f, 0f, _dark);
			_vignette.enabled = firstPerson && _dark > .005f;
		}

		if (_black != null)
		{
			_black.color = new Color(0f, 0f, 0f, _fade);
			_black.enabled = _fade > 0.001f;
			if (_black.enabled)
			{
				// The black covers everything but EFT's extraction countdown, while it runs.
				FultonExtractionCountdown.KeepAboveFade();
			}
		}

		TickWind(dt);
	}

	private void TickWind(float dt)
	{
		if (!_cosmetic)
		{
			return;
		}

		if (_windFailed) return;
		float target = _windTarget * (1f - _fade);
		_windVolume = Mathf.Lerp(_windVolume, target, 1f - Mathf.Exp(-dt * (target > _windVolume ? 19f : 6f)));
		try
		{
			var loop = _wind == null ? FultonSounds.ReadyWind() : null;
			if (_wind == null && loop != null && _overlay != null)
			{
				_wind = _overlay.AddComponent<AudioSource>();
				_wind.clip = loop;
				_wind.loop = true;
				_wind.spatialBlend = 0f;
				_wind.playOnAwake = false;
				_wind.dopplerLevel = 0f;
				BetterAudio betterAudio = Singleton<BetterAudio>.Instance;
				if (betterAudio != null)
				{
					_wind.outputAudioMixerGroup = betterAudio.EnvTechnicalSoundsGroup;
				}

				_wind.volume = 0f;
			}

			if (_wind != null)
			{
				if (_windVolume > .005f && !_wind.isPlaying) _wind.Play();
				_wind.volume = _windVolume;
				float pitch = .86f + .23f * Mathf.Clamp01(_airSpeed / FullWindSpeed);
				_wind.pitch = Mathf.Lerp(_wind.pitch, pitch, 1f - Mathf.Exp(-dt * 6f));
			}
		}
		catch (Exception ex)
		{
			_windFailed = true;
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton wind sound stopped: {ex.Message}");
		}
	}

	private void TakeBlur()
	{
		if (_blur != null)
		{
			return;
		}

		try
		{
			Camera camera = Camera.main;
			if (camera == null) return;
			CC_RadialBlur blur = camera.GetComponent<CC_RadialBlur>();
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton pickup view: screen {Screen.width}x{Screen.height}, " +
				$"camera {camera.pixelWidth}x{camera.pixelHeight}, scaled {camera.scaledPixelWidth}x{camera.scaledPixelHeight}, " +
				$"target {(camera.targetTexture == null ? "display" : "texture")}, native radial blur {blur != null}.");
			if (blur == null || blur.shader == null || !blur.shader.isSupported)
			{
				return;
			}

			_blur = blur;
			_blurWasEnabled = blur.enabled;
			_blurWasAmount = blur.amount;
			_blurAccumulator = FindBlurAccumulator(camera, blur);
		}
		catch (Exception)
		{
			_blur = null;
		}
	}

	/// <summary>Whether EFT wants its blur on now (it may have changed during the snatch).</summary>
	private bool EftWantsBlur => _blurAccumulator != null ? _blurAccumulator.Enabled : _blurWasEnabled;

	/// <summary>EFT's accumulator that drives <paramref name="blur"/> (it only switches the effect when a pain effect starts or ends).</summary>
	private static EffectsController.EffectAccumulator FindBlurAccumulator(Camera camera, CC_RadialBlur blur)
	{
		try
		{
			EffectsController controller = camera.GetComponent<EffectsController>();
			if (controller != null && s_effectAccumulators?.GetValue(controller) is IEnumerable<EffectsController.EffectAccumulator> accumulators)
			{
				foreach (EffectsController.EffectAccumulator accumulator in accumulators)
				{
					if (accumulator is EffectsController.CC_RadialBlurAccumulator radial && radial.cc_RadialBlur_0 == blur)
					{
						return radial;
					}
				}
			}
		}
		catch (Exception)
		{
			// Fall back to the state the blur was in when it was borrowed.
		}

		return null;
	}

	private void ReleaseBlur()
	{
		if (_blur == null)
		{
			return;
		}

		try
		{
			// Hand the effect back as EFT now wants it: on while a pain effect runs (its controller sets
			// the amount again from its next update), off otherwise.
			bool on = EftWantsBlur;
			if (_blurAccumulator == null && on)
			{
				_blur.amount = _blurWasAmount;
			}

			_blur.enabled = on;
		}
		catch (Exception)
		{
		}

		_blur = null;
		_blurAccumulator = null;
	}

	private void BuildOverlay(Transform parent)
	{
		_overlay = new GameObject("TSC Fulton Overlay");
		_overlay.transform.SetParent(parent, false);
		// The vignette darkens the scene under EFT's HUD (its canvases are at 0 and up). The fade covers
		// everything (EFT's extraction countdown is lifted over it while it runs:
		// FultonExtractionCountdown.KeepAboveFade); it is a root canvas of its own, not nested in the
		// vignette's, as a nested canvas sorts with its parent and would be drawn at -100 too.
		_vignette = AddLayer(_overlay, "Vignette", -100, VignetteSprite());
		_fadeRoot = new GameObject("TSC Fulton Fade");
		_fadeRoot.transform.SetParent(parent, false);
		_black = AddLayer(_fadeRoot, "Black", FultonHudFade.TopOrder, null);
	}

	private static Image AddLayer(GameObject host, string name, int sortingOrder, Sprite sprite)
	{
		Canvas canvas = host.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = sortingOrder;
		var imageObject = new GameObject(name, typeof(RectTransform));
		imageObject.transform.SetParent(host.transform, false);
		var rect = (RectTransform)imageObject.transform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		Image image = imageObject.AddComponent<Image>();
		image.raycastTarget = false;
		image.sprite = sprite;
		image.color = new Color(0f, 0f, 0f, 0f);
		image.enabled = false;
		return image;
	}

	/// <summary>Clear in the middle, darkening smoothly to the edges and corners.</summary>
	private Sprite VignetteSprite()
	{
		const int size = 128;
		_vignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "TSC Fulton vignette", wrapMode = TextureWrapMode.Clamp };
		var pixels = new Color32[size * size];
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float dx = (x + 0.5f) / size * 2f - 1f;
				float dy = (y + 0.5f) / size * 2f - 1f;
				float r = Mathf.Sqrt(1.29f * dx * dx + dy * dy);
				float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1.18f, r));
				pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
			}
		}

		_vignetteTexture.SetPixels32(pixels);
		_vignetteTexture.Apply(false, true);
		_vignetteSprite = Sprite.Create(_vignetteTexture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
		return _vignetteSprite;
	}

	internal void CoverHandoff()
	{
		if (_fadeRoot == null || _black == null) return;
		try
		{
			_black.enabled = true;
			_black.color = Color.black;
			_fadeRoot.transform.SetParent(null, false);
			_fadeRoot.AddComponent<FultonExitCover>().Black = _black;
			_fadeRoot = null;
			_black = null;
		}
		catch (Exception ex) { FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton exit fade skipped: {ex.Message}"); }
	}

	public void Dispose()
	{
		_rider = null;
		ReleaseBlur();
		if (_wind != null)
		{
			_wind.Stop();
		}

		if (_overlay != null)
		{
			Object.Destroy(_overlay);
		}

		if (_fadeRoot != null)
		{
			Object.Destroy(_fadeRoot);
		}

		if (_vignetteSprite != null)
		{
			Object.Destroy(_vignetteSprite);
		}

		if (_vignetteTexture != null)
		{
			Object.Destroy(_vignetteTexture);
		}

		_overlay = null;
		_fadeRoot = null;
		_black = null;
		_wind = null;
	}
}
