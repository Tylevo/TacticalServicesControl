using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// The leased aircraft owns the renderers. The host owns the arrival events.
internal sealed class JetTrailDisplay
{
	private sealed class Streak
	{
		internal Vector3 Source, End;
		internal float Begin, Arrival;
		internal LineRenderer Line;
		internal CancellationToken Token;
	}

	private readonly List<Streak> _active = new(50);
	private readonly Stack<LineRenderer> _free = new();
	private int _queued, _displayed;
	internal bool Pending => _active.Count != 0;

	internal void Queue(A10TracerSegment[] segments, float clock, Vector3 origin, Vector3 forward, CancellationToken token)
	{
		foreach (var segment in segments)
		{
			if (!JetTrailMotion.TryWindow(segment, origin, forward, out var start, out var end)) continue;
			_queued++;
			if (clock + end <= Time.time) continue;
			_active.Add(new Streak
			{
				Begin = clock + start, Arrival = clock + end, End = segment.TracerEnd, Token = token
			});
		}
	}

	internal void Tick(float now, Vector3 emitter, Vector3 forward)
	{
		for (int i = _active.Count - 1; i >= 0; i--)
		{
			var s = _active[i];
			if (s.Token.IsCancellationRequested || now >= s.Arrival)
			{
				if (s.Line != null)
				{
					s.Line.enabled = false;
					_free.Push(s.Line);
				}
				_active.RemoveAt(i);
				continue;
			}

			if (now < s.Begin) continue;
			float progress = (now - s.Begin) / (s.Arrival - s.Begin);
			if (s.Line == null)
			{
				_displayed++;
				// Freeze the actual model's emitter once. Catch up late packets
				// without dragging the entire trail along with the plane.
				s.Source = emitter - forward * ((now - s.Begin) * A10ShotPlanner.StrafeSpeed);
				s.Line = _free.Count > 0 ? _free.Pop() :
					A10Behaviour.AddTracerLine(new GameObject("TSC flight streak"), emitter, emitter, 0f, 0f);
				s.Line.startColor = new Color(1f, 0.42f, 0.08f, 0.06f);
				s.Line.endColor = new Color(1f, 0.86f, 0.50f, 0.93f);
			}

			s.Line.enabled = JetTrailMotion.Sample(s.Source, s.End, progress, out var tail, out var head);
			s.Line.SetPosition(0, tail);
			s.Line.SetPosition(1, head);
			float width = Mathf.Lerp(0.34f, 0.055f, progress);
			s.Line.startWidth = width * 0.26f;
			s.Line.endWidth = width;
		}
		if (!Pending)
		{
			FireSupportPlugin.LogSource?.LogInfo($"TSC moving flight streaks displayed={_displayed}/{_queued}.");
			_displayed = _queued = 0;
		}
	}

	internal void Clear()
	{
		foreach (var s in _active) if (s.Line != null) _free.Push(s.Line);
		_active.Clear();
		_displayed = _queued = 0;
		while (_free.Count > 0)
		{
			var line = _free.Pop();
			if (line == null) continue;
			line.enabled = false;
			Object.Destroy(line.gameObject);
		}
	}
}
