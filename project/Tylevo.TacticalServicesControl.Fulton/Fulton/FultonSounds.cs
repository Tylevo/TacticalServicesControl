using Comfort.Common;
using EFT;
using System;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>
/// The balloon, catch and radio use procedural audio. The carabiner uses the
/// same short, preloaded recording as the hoist.
/// </summary>
internal static class FultonSounds
{
	private static AudioClip? s_hiss;
	private static AudioClip? s_launch;
	private static AudioClip? s_snatch;
	private static AudioClip? s_wind;
	private static Task<float[]>? s_windSamples;
	private static AudioClip? s_squelch;
	private static AudioClip? s_buckle;

	public static AudioClip CarabinerClick() => HarnessFoley.Lock();

	public static AudioClip BuckleClick() => s_buckle ??= Make("TSC Fulton handle", FultonAudioMath.BuckleSamples());

	public static AudioClip HeliumHiss() => s_hiss ??= Make("TSC Fulton helium hiss", FultonAudioMath.HeliumHissSamples());

	public static AudioClip Launch() => s_launch ??= Make("TSC Fulton launch", FultonAudioMath.LaunchSamples());

	public static AudioClip Snatch() => s_snatch ??= Make("TSC Fulton line snatch", FultonAudioMath.SnatchSamples());

	// Only the deterministic sample generator runs off-thread. Upload the finished
	// loop on Unity's thread during the brace, without waiting on a worker at lift-off.
	internal static void PrepareWind()
	{
		if (s_wind == null) s_windSamples ??= Task.Run(FultonAudioMath.WindRoarLoopSamples);
	}

	internal static AudioClip? ReadyWind()
	{
		if (s_wind != null || s_windSamples?.IsCompleted != true) return s_wind;
		var ready = s_windSamples;
		s_windSamples = null;
		s_wind = Make("TSC Fulton wind roar", ready.GetAwaiter().GetResult());
		return s_wind;
	}

	public static AudioClip RadioSquelch() => s_squelch ??= Make("TSC Fulton radio squelch", FultonAudioMath.RadioSquelchSamples());

	private static AudioClip Make(string name, float[] samples)
	{
		AudioClip clip = AudioClip.Create(name, samples.Length, 1, FultonAudioMath.SampleRate, false);
		clip.SetData(samples, 0);
		return clip;
	}

	/// <summary>
	/// Plays <paramref name="clip"/> from a new source on <paramref name="host"/> (removed with it), in
	/// EFT's technical-sounds mix. Returns the source, or null when it could not play.
	/// </summary>
	public static AudioSource? Play(GameObject? host, Func<AudioClip> clip, float volume, float minDistance, float maxDistance,
		float spatialBlend = 1f) => Prepare(host, clip, volume, minDistance, maxDistance, spatialBlend, play: true);

	internal static AudioSource? Prepare(GameObject? host, Func<AudioClip> clip, float volume, float minDistance, float maxDistance,
		float spatialBlend = 1f, bool play = false)
	{
		if (host == null)
		{
			return null;
		}

		try
		{
			AudioSource source = host.AddComponent<AudioSource>();
			source.playOnAwake = false;
			source.loop = false;
			source.spatialBlend = spatialBlend;
			source.rolloffMode = AudioRolloffMode.Logarithmic;
			source.minDistance = minDistance;
			source.maxDistance = maxDistance;
			source.dopplerLevel = 0f;
			source.volume = volume;
			BetterAudio betterAudio = Singleton<BetterAudio>.Instance;
			if (betterAudio != null)
			{
				source.outputAudioMixerGroup = betterAudio.EnvTechnicalSoundsGroup;
			}

			source.clip = clip();
			if (play) source.Play();
			return source;
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton sound: {ex.Message}");
			return null;
		}
	}

	public static void Release()
	{
		foreach (AudioClip? clip in new[] { s_hiss, s_launch, s_snatch, s_wind, s_squelch, s_buckle })
		{
			if (clip != null)
			{
				Object.Destroy(clip);
			}
		}

		s_hiss = null;
		s_launch = null;
		s_snatch = null;
		s_windSamples = null;
		s_wind = null;
		s_squelch = null;
		s_buckle = null;
	}
}
