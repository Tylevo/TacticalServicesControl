using System;
using System.IO;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal enum HarnessTake
{
	CaseLift, Grip, Unfold, Shoulder, Settle, ChestSnap, Draw, Tuck, Waist, LegLeft,
	LeftSnap, LegRight, RightSnap, PullLeft, PullRight, Pat, Gate, Lock, Catch, Release
}

internal static class HarnessWave
{
	internal const int Rate = 48000;

	// The offline renderer in extras/hoist-assets writes a fixed 44-byte PCM header.
	// Reject unexpected formats instead of interpreting metadata as loud audio.
	internal static float[] Read(Stream stream)
	{
		if (stream.Length < 46 || stream.Length > 44 + Rate * 2 || stream.Length % 2 != 0)
			throw new InvalidDataException("Invalid cue size");
		using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
		if (reader.ReadInt32() != 0x46464952 || reader.ReadInt32() != stream.Length - 8 ||
		    reader.ReadInt32() != 0x45564157 || reader.ReadInt32() != 0x20746d66 || reader.ReadInt32() != 16 ||
		    reader.ReadInt16() != 1 || reader.ReadInt16() != 1 || reader.ReadInt32() != Rate ||
		    reader.ReadInt32() != Rate * 2 || reader.ReadInt16() != 2 || reader.ReadInt16() != 16 ||
		    reader.ReadInt32() != 0x61746164 || reader.ReadInt32() != stream.Length - 44)
			throw new InvalidDataException("Expected mono 48 kHz PCM16");
		var samples = new float[(stream.Length - 44) / 2];
		for (int i = 0; i < samples.Length; ++i)
			samples[i] = reader.ReadInt16() / 32768f;
		return samples;
	}
}
