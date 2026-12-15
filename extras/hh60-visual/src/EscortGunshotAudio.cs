using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.DependencyManager;
using Diz.Resources;
using EFT;
using UnityEngine;

namespace TscHh60Visual
{
    // One aircraft owns one native dependency-graph retain, including the bank's
    // dependencies. It never unloads a shared bundle or destroys shared clips.
    // The NSV Utyos's own two banks: utes_main (close, distant, far) and utes_tail
    // (the release echoes). In the game's own bundle utes_main holds one fire loop
    // per distance (16 rounds in 1.622 s, played while the trigger is held, the
    // echo once on release). A sound mod can replace the bundle: Sound Engine
    // Backport's EFT 1.0 bank holds four single shots per distance (each with its
    // own echo) and keeps the loop echoes. The clips are taken by their place in
    // the bank, any name; the bank's kind decides how the guns play them.
    internal sealed class EscortGunshotAudio : IDisposable
    {
        internal const string BundleKey = "assets/content/audio/banks/ak74.bundle";
        internal const string BankName = "utes_tail";
        internal const string LoopBankName = "utes_main";
        private const float TimeoutSeconds = 15f;
        private DependencyGraph<IEasyBundle>.Token _retain;
        private IEasyAssets _assets;
        private Task _loading;
        private AudioClip[][] _main, _tails;
        private bool _started, _disposed, _ready, _tailsTried;
        private float _deadline;

        internal bool Available => !_disposed && _ready && _main != null;
        // The main bank's clips per distance (close, distant, far): one fire loop each, or the single-shot variants.
        internal AudioClip[][] Main => Available ? _main : null;
        // Whether the main bank holds fire loops (the game's own) rather than single shots (an EFT 1.0 bank).
        internal bool MainIsLoop => Available && IsLoopBank(_main);
        // The release echoes (close, distant, far), or null when the echo bank is missing.
        internal AudioClip[] Tails => Available && _tails != null ? new[] { _tails[0][0], _tails[1][0], _tails[2][0] } : null;
        internal string Failure { get; private set; }
        internal string TailFailure { get; private set; }

        // The clip names, for the log.
        internal string Describe()
        {
            if (!Available) return "none";
            string Names(AudioClip[][] set) => set == null ? "none" : string.Join(" | ", Array.ConvertAll(set, g => string.Join(", ", Array.ConvertAll(g, c => c.name))));
            return LoopBankName + " (" + (MainIsLoop ? "fire loops" : "single shots") + "): " + Names(_main) + "; " + BankName + ": " + Names(_tails);
        }

        // A loop bank: one clip per distance, named as a loop (the game's own: kord_outdoor_close_loop and so on).
        internal static bool IsLoopBank(AudioClip[][] main)
        {
            if (main == null || main.Length < 3) return false;
            foreach (var group in main)
                if (group == null || group.Length != 1 || group[0] == null || !group[0].name.EndsWith("_loop", StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }

        internal IEnumerator Load(Func<bool> stillCurrent)
        {
            if (_started || _disposed) yield break;
            _started = true;
            try
            {
                if (stillCurrent == null || !stillCurrent()) yield break;
                if (!Begin()) yield break;
                while (!_disposed)
                {
                    if (!stillCurrent()) { Failure = "escort preparation cancelled"; yield break; }
                    if (Poll()) yield break;
                    yield return null;
                }
            }
            finally
            {
                // Also runs if the host disposes a suspended load coroutine.
                if (!_ready || _disposed) Release();
            }
        }

        private bool Begin()
        {
            try
            {
                _assets = Singleton<IEasyAssets>.Instance;
                if (_assets == null) throw new InvalidOperationException("native asset manager unavailable");
                _deadline = Time.realtimeSinceStartup + TimeoutSeconds;
                _retain = _assets.Retain(new[] { BundleKey });
                if (_retain == null) throw new InvalidOperationException("native audio retain unavailable");
                _loading = EasyAssetsExtensions.LoadBundles(_retain);
                if (_loading == null) throw new InvalidOperationException("native audio loading job unavailable");
                return true;
            }
            catch (Exception error) { Failure = error.GetBaseException().Message; return false; }
        }

        // Returns true when complete, including a bounded nonfatal failure.
        private bool Poll()
        {
            try
            {
                if (Time.realtimeSinceStartup >= _deadline) throw new TimeoutException("native gunshot audio load exceeded 15 seconds");
                if (!_loading.IsCompleted) return false;
                _loading.GetAwaiter().GetResult();
                if (_main == null) _main = BankClips(LoopBankName);
                if (!_tailsTried)
                {
                    // The echoes are optional: single shots carry their own, and a loop can end without one.
                    _tailsTried = true;
                    try { _tails = BankClips(BankName); }
                    catch (Exception error) { _tails = null; TailFailure = error.GetBaseException().Message; }
                }
                foreach (AudioClip[][] set in new[] { _main, _tails })
                {
                    if (set == null) continue;
                    foreach (AudioClip[] group in set)
                        foreach (AudioClip clip in group)
                        {
                            if (clip == null || clip.loadState == AudioDataLoadState.Failed)
                                throw new InvalidOperationException("native NSV audio data failed loading: " + (clip != null ? clip.name : "a missing clip"));
                            if (clip.loadState != AudioDataLoadState.Loaded) return false;
                        }
                }
                _ready = true;
                return true;
            }
            catch (Exception error) { Failure = error.GetBaseException().Message; return true; }
        }

        // The close, distant and far clip groups of one NSV bank (every usable choice, any name), their audio data loading.
        private AudioClip[][] BankClips(string bankName)
        {
            var bank = _assets.GetAsset<SoundBank>(BundleKey, bankName);
            if (bank == null || bank.name != bankName || bank.Environments == null || bank.Environments.Length == 0 ||
                bank.Environments[0].Clips == null || bank.Environments[0].Clips.Length < 3)
                throw new InvalidOperationException("native NSV sound bank is incomplete: " + bankName);
            var groups = new AudioClip[3][];
            for (int i = 0; i < groups.Length; i++)
            {
                var usable = new List<AudioClip>();
                var choices = bank.Environments[0].Clips[i]?.Clips;
                if (choices != null)
                    foreach (var clip in choices)
                        if (clip != null && EscortBenchSafetyPolicy.Finite(clip.length) && clip.length > 0f) usable.Add(clip);
                if (usable.Count == 0)
                    throw new InvalidOperationException("native NSV sound bank " + bankName + " has no clip for distance " + i);
                foreach (var clip in usable)
                    if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData())
                        throw new InvalidOperationException("native NSV audio data refused loading: " + clip.name);
                groups[i] = usable.ToArray();
            }
            return groups;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _ready = false;
            _main = null;
            _tails = null;
            Release();
        }

        private void Release()
        {
            var token = _retain;
            _retain = null;
            _assets = null;
            if (_loading != null)
            {
                // Native loading can finish after a cancelled/expired preparation.
                // Observe errors without a continuation that touches Unity objects.
                _loading.ContinueWith(task => { var ignored = task.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
                _loading = null;
            }
            if (token == null) return;
            try { token.Release(); }
            catch (Exception error) { Hh60Controller.Log?.LogWarning("[EscortBench] Native gunshot audio retain release failed: " + error.Message); }
        }
    }
}
