using System;
using System.IO;
using SamSWAT.FireSupport.ArysReloaded.Fulton;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;
using Object = UnityEngine.Object;
using V = System.Numerics.Vector3;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>The same animated pieces, fitted vest and leg loops used at the winch.
/// Fulton supplies the suspension line and carabiner, so no hook or bridle is spawned.</summary>
internal sealed class FultonRescueHarness : IDisposable
{
	private readonly GameObject _moving = new("TSC Fulton rescue harness");
	private readonly HoistDelivery.Part[] _parts;
	private readonly V _pivot;
	private readonly HoistHarnessProp _worn;
	private bool _finished;
	private long _slowestDraw;
	private float _slowestFrame, _longestGap, _gapFrame, _previousFrame;
	internal HoistDeliveryClip Clip { get; }
	internal V Shift => _worn.LinkShift;
	// Load once before the first interaction, so reading the meshes cannot
	// interrupt a grip. The older shared take remains available on missing data.
	private static bool s_checked;
	internal static HoistDeliveryClip Dressing { get; private set; }
	private readonly AudioSource _observerCloth;
	private int _nextContact;
	internal bool FromCase { get; }
	internal bool Playing { get; private set; }
	internal bool Worn => _finished;
	internal float CurrentFrame { get; private set; }
	internal Vector3 Origin { get; private set; }
	internal Quaternion Facing { get; private set; }
	internal static void PreloadCase()
	{
		if (s_checked) return;
		s_checked = true;
		try
		{
			string file = Path.Combine(FultonAddonPlugin.Directory ?? string.Empty, "assets", "content", "fulton", FultonDressing.FileName);
			using var input = File.OpenRead(file);
			var data = new HoistDeliveryClip(input, fromCase: true);
			if (!Array.Exists(data.Parts, p => p.Name == "Harness • Link") ||
				!Array.Exists(data.Parts, p => p.Name == "Fitting • Sling L") ||
				!Array.Exists(data.Parts, p => p.Name == "Fitting • Sling R"))
				throw new InvalidDataException("Missing case harness or leg slings.");
			Dressing = data;
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton case animation ready ({data.Keys.Length} frames).");
		}
		catch (Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton case animation unavailable, using shared pickup. {ex.Message}");
		}
	}

	internal static FultonRescueHarness Create(EFT.Player player, Transform[] bones, bool fromCase)
	{
		var clip = HoistDelivery.SharedClip() ?? throw new InvalidOperationException("The delivery animation is unavailable.");
		return new FultonRescueHarness(player, bones, clip, fromCase && Dressing != null);
	}

	private FultonRescueHarness(EFT.Player player, Transform[] bones, HoistDeliveryClip clip, bool fromCase)
	{
		Clip = clip;
		FromCase = fromCase;
		_moving.SetActive(false);
		try
		{
			_worn = HoistHarnessProp.Wear(bones, v2: true) ?? throw new InvalidOperationException("The seat or chest mesh is unavailable.");
			// The local player already hears the action from FultonSuitUp.
			if (fromCase && player != null && !player.IsYourPlayer)
			{
				HarnessFoley.Prepare();
				_observerCloth = HoistSounds.CreateSource(_moving, .58f, 1.1f, 14f);
			}
			_worn.Fit(player);
			_worn.SetWorn(false);
			var delivery = FromCase ? Dressing : Clip;
			var geometry = delivery.Parts;
			int pivot = Array.FindIndex(geometry, g => g.Name == "Harness • Link");
			_pivot = delivery.At(FultonRescueMotion.Start).A.Parts[pivot].Position;
			_parts = new HoistDelivery.Part[geometry.Length];
			var closed = delivery.Keys[FromCase ? (int)FultonDressing.Release : HoistDeliveryClip.End].Parts;
			for (int i = 0; i < geometry.Length; i++)
			{
				string name = geometry[i].Name;
				if ((!FromCase && geometry[i].WinchFitting) || name.StartsWith("Hook ", StringComparison.Ordinal) ||
					name.StartsWith("Delivery bridle", StringComparison.Ordinal) ||
					name.StartsWith("Pull tab", StringComparison.Ordinal)) continue;
				_parts[i] = new HoistDelivery.Part(_moving.transform, geometry[i]);
				_parts[i].Bind(_worn, closed[pivot], closed[i]);
			}
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	internal void DrawCase(float frame, Vector3 origin, Quaternion facing, bool left)
	{
		if (_finished) return;
		long started = Stopwatch.GetTimestamp();
		Playing = true;
		CurrentFrame = frame;
		Origin = origin;
		Facing = facing;
		var sample = Dressing.At(frame);
		_moving.transform.SetPositionAndRotation(origin, facing);
		_moving.transform.localScale = left ? new Vector3(-1f, 1f, 1f) : Vector3.one;
		if (!_moving.activeSelf) _moving.SetActive(true);
		if (_observerCloth != null && FultonDressing.Observe(frame, ref _nextContact, out var sound))
			HarnessFoley.Play(_observerCloth, sound);
		float fit = HoistDeliveryClip.Blend(frame, 821, FultonDressing.Release);
		if (fit > 0f) _worn.Update();
		for (int i = 0; i < _parts.Length; i++)
		{
			var part = _parts[i];
			if (part == null) continue;
			part.Show(sample, i);
			// Mirrored triangles cannot interpolate through their own reflection.
			// Swap that version at the last check while the camera is rising.
			if (fit > 0f && !left && !Dressing.Parts[i].OriginalLoop)
				part.Fit(fit, fit, Vector3.zero, Quaternion.identity);
		}
		if (frame >= FultonDressing.Release) Finish();

		// A long game frame can come from outside the vest. Measure the CPU
		// work separately and log once, after the last strap is attached.
		if (frame < 285f) return;
		long elapsed = Stopwatch.GetTimestamp() - started;
		if (elapsed > _slowestDraw)
		{
			_slowestDraw = elapsed;
			_slowestFrame = frame;
		}
		if (_previousFrame > 0f && Time.unscaledDeltaTime > _longestGap)
		{
			_longestGap = Time.unscaledDeltaTime;
			_gapFrame = _previousFrame;
		}
		_previousFrame = frame;
		if (_finished)
		{
			FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton strap timing: peak vest CPU {_slowestDraw * 1000d / Stopwatch.Frequency:0.00} ms at frame {_slowestFrame:0.0}, " +
				$"longest game frame {_longestGap * 1000f:0.00} ms after frame {_gapFrame:0.0}.");
		}
	}

	internal void Draw(FultonDonFrame frame, Vector3 spot, Quaternion facing)
	{
		if (_finished) return;
		float source = FultonRescueMotion.DressingFrame(frame.Time);
		var sample = Clip.At(source);
		FultonRescueMotion.Lift(frame, _pivot, out var offset, out var scale, out var turn);
		_moving.transform.SetPositionAndRotation(spot + facing * new Vector3(offset.X, offset.Y, offset.Z),
			facing * new Quaternion(turn.X, turn.Y, turn.Z, turn.W));
		_moving.transform.localScale = new Vector3(scale.X, scale.Y, scale.Z);
		if (!_moving.activeSelf) _moving.SetActive(true);
		float seat = FultonRescueMotion.Seat(source);
		float chest = FultonRescueMotion.Chest(source);
		_worn.Update();
		for (int i = 0; i < _parts.Length; i++)
		{
			_parts[i]?.Show(sample, i);
			if (seat > 0f) _parts[i]?.Fit(seat, chest, Vector3.zero, Quaternion.identity);
		}
		if (chest >= 1f) Finish();
	}

	internal void Finish()
	{
		if (_finished) return;
		_finished = true;
		Playing = false;
		foreach (var part in _parts) part?.KeepClasp(_worn);
		_worn.SetWorn(true);
		_worn.Update();
		_moving.SetActive(false);
	}

	internal void Update()
	{
		if (_finished) _worn.Update();
	}
	internal void ForEachRenderer(Action<Renderer> action) => _worn.ForEachRenderer(action);
	internal void Bare(bool bare) => _worn.SetFirstPersonBare(bare);
	internal void Clear(Vector3 eye) => _worn.KeepClearOf(eye);
	internal void Visible(bool value)
	{
		if (_finished) _worn.SetWorn(value);
		else _moving.SetActive(value);
	}

	public void Dispose()
	{
		if (_moving != null)
		{
			_moving.SetActive(false);
			Object.Destroy(_moving);
		}
		if (_parts != null) foreach (var part in _parts) part?.Dispose();
		_worn?.Dispose();
	}
}
