using System;
using UnityEngine;
using Object = UnityEngine.Object;

#nullable enable

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Shared by the local and observed harnesses. Access on the Unity thread.</summary>
internal static class HarnessFoley
{
	private static readonly AudioClip?[] Clips = new AudioClip?[Enum.GetValues(typeof(HarnessTake)).Length];

	// Load before either fitting starts. PlayOneShot can then overlap the short strap pulls
	// without decoding, adding sources, or changing pitch on an earlier sound.
	internal static void Prepare()
	{
		for (int i = 0; i < Clips.Length; ++i)
		{
			if (Clips[i] != null) continue;
			var take = (HarnessTake)i;
			AudioClip? clip = null;
			try
			{
				using var stream = FireSupportPlugin.Content.Harness.Open(take + ".wav");
				var samples = HarnessWave.Read(stream);
				clip = AudioClip.Create($"TSC harness {take}", samples.Length, 1, HarnessWave.Rate, false);
				if (!clip.SetData(samples, 0)) throw new InvalidOperationException("Unity rejected the samples");
				Clips[i] = clip;
			}
			catch (Exception ex)
			{
				if (clip != null) Object.Destroy(clip);
				FireSupportPlugin.LogSource?.LogWarning($"TSC harness sound {take} unavailable: {ex.Message}");
			}
		}
	}

	internal static AudioClip? Get(HarnessTake take) => Clips[(int)take];

	internal static AudioClip Lock()
	{
		if (Get(HarnessTake.Lock) == null) Prepare();
		return Get(HarnessTake.Lock) ?? HoistSounds.Click();
	}

	internal static void Play(AudioSource? source, HarnessTake take)
	{
		var clip = Get(take);
		if (source == null || !source.isActiveAndEnabled || clip == null) return;
		try
		{
			source.PlayOneShot(clip);
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC harness playback {take}: {ex.Message}");
		}
	}

	internal static void Release()
	{
		for (int i = 0; i < Clips.Length; ++i)
		{
			if (Clips[i] != null) Object.Destroy(Clips[i]);
			Clips[i] = null;
		}
	}
}
