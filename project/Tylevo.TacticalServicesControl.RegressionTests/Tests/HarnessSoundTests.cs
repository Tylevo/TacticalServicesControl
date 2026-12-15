using SamSWAT.FireSupport.ArysReloaded.Unity;

internal static class HarnessSoundTests
{
	[RegressionTest]
	private static void EveryHarnessTakeIsPlayableAndDistinct()
	{
		var audio = ClientContentTests.Content.Harness;
		var hashes = new HashSet<string>();
		foreach (var take in Enum.GetValues<HarnessTake>())
		{
			var bytes = audio.Bytes(take + ".wav");
			var samples = HarnessWave.Read(new MemoryStream(bytes));
			AssertEx.True(hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))), take.ToString());
			AssertEx.True(samples.Length > 4800 && samples.Length < HarnessWave.Rate && samples.Max(x => Math.Abs(x)) is > .1f and < .97f, take.ToString());
			AssertEx.True(samples[0] == 0 && samples[^1] == 0, "no clicks at clip edges");
			bytes[22] = 2;
			try { HarnessWave.Read(new MemoryStream(bytes)); throw new Exception("stereo file accepted"); }
			catch (InvalidDataException) { }
		}
	}

	[RegressionTest]
	private static void ObserverHearsOneContactPerGestureEvenWithPoseCorrections()
	{
		var seen = new HashSet<HarnessTake>();
		int next = 0;
		for (int frame = 0; frame <= 870; frame += 3)
		{
			if (FultonDressing.Observe(frame, ref next, out var cue))
			{
				AssertEx.Equal(FultonDressing.TakeAt(next - 1), cue);
				AssertEx.True(seen.Add(cue), "unique sound per action");
			}
			AssertEx.False(FultonDressing.Observe(frame - 9, ref next, out _), "old poses stay quiet");
		}
		AssertEx.Equal(16, seen.Count);
		next = 0;
		AssertEx.False(FultonDressing.Observe(580, ref next, out _), "skip past audio on late arrival");
		AssertEx.True(FultonDressing.Observe(612, ref next, out var click), "resume with next buckle");
		AssertEx.Equal(HarnessTake.LeftSnap, click);
	}
}
