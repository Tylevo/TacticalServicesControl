using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;
using UnityEngine;
using V = System.Numerics.Vector3;
using Q = System.Numerics.Quaternion;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal sealed partial class FultonSequence
{
	private static int s_sceneId;
	private FultonSceneFrame _published;
	private float _nextScene, _sceneStart, _nextReliable;
	private bool _sceneClosed, _sceneWarning;
	private FultonChutePose _canopy;
	private Vector3 _lineBottom, _lineTop, _lineSway;
	private Vector3? _via;
	private float _lineSlack;

	// Sample the final positions, including a go-around, the manually timed
	// launch and any abort. The observer never runs a second flight planner.
	private void PublishScene(bool ending = false)
	{
		var send = FultonSceneSync.Publish;
		if (send == null || _sceneClosed || (_published == null && (ending || _player == null || _kit == null))) return;
		try
		{
			float now = Time.unscaledTime;
			if (ending)
			{
				_sceneClosed = true;
				send(new FultonSceneFrame
				{
					Stream = _published.Stream, Owner = _published.Owner, Number = _published.Number + 1,
					Time = Mathf.Max(_published.Time, now - _sceneStart), Flags = FultonView.End
				}, true);
				return;
			}
			if (_published != null && now < _nextScene) return;
			if (_published == null) _sceneStart = now;
			_nextScene = now + .05f;
			var f = new FultonSceneFrame
			{
				Stream = _published?.Stream ?? (DedicatedServices.IsCaller ? DedicatedServices.Stream : ++s_sceneId), Owner = _published?.Owner ?? _player.ProfileId,
				Number = (_published?.Number ?? 0) + 1, Time = now - _sceneStart, Clock = _clock,
				Kind = (int)_site.AirframeKind, Wind = Vec(_wind.IsWindy ? _wind.Downwind : _site.Rotation * Vector3.right),
				Passes = _nextPass, Flares = _nextFlare
			};
			if (_aircraft?.Transform != null)
			{
				f.Flags |= FultonView.Plane;
				f.Plane = Vec(_aircraft.CatchPointWorld);
				f.Heading = Rot(_aircraft.Transform.rotation);
				if (_effects != null)
				{
					if (_effects.LandingLightsOn(_clock)) f.Flags |= FultonView.LandingLights;
					if (_nextPass > 0) f.PassAge = Mathf.Max(0f, _clock - _effects.FlybyStart(_nextPass - 1));
					if (_nextFlare > 0) f.FlareAge = Mathf.Max(0f, _clock - _effects.FlareTimes[_nextFlare - 1]);
				}
			}
			if (_kit?.Root != null && _kit.Root.activeSelf)
			{
				f.Flags |= FultonView.Kit;
				f.Kit = Vec(_kit.Position);
				f.KitTurn = Rot(_kit.Root.transform.rotation);
				f.Pull = _kit.HandlePulled;
				if (_kit.ClipTaken)
				{
					f.Flags |= FultonView.Clip;
					f.ClipSide = _kit.PlayerClipSide;
				}
				if (_kit.HarnessCase != null)
				{
					f.Side = _kit.HarnessCase.Side;
					f.Step = _kit.HarnessCase.Step;
					f.CaseTime = Mathf.Max(0f, _kit.HarnessCase.PlayTime);
				}
				if (_drop != null && _kitReleased)
				{
					f.Flags |= FultonView.Drop;
					if (_chute is FultonNativeChute) f.Flags |= FultonView.NativeChute;
					if (_kitLanded) f.Flags |= FultonView.Landed;
					f.Velocity = Vec(_canopy.Velocity);
					f.Away = Vec(_canopy.Away);
					f.Open = Mathf.Clamp01(_canopy.Open01);
					f.Collapse = Mathf.Clamp01(_canopy.Collapse01);
					f.Opening = _canopy.SecondsOpening;
					f.Landed = _canopy.SecondsLanded;
				}
				if (_hissPlayed) f.Flags |= FultonView.Hiss;
				if (_launched) f.Flags |= FultonView.Fired;
				f.LaunchAge = float.IsFinite(_launchAt) ? _clock - _launchAt : -10f;
			}
			if (_balloon?.Transform != null)
			{
				f.Flags |= FultonView.Balloon;
				if (_balloonLights != null) f.Flags |= FultonView.Lamps;
				if (!FultonLifecycle.IsPreCatch(_lifecycle.Phase)) f.Flags |= FultonView.Released;
				f.Balloon = Vec(_balloon.Transform.position);
				f.BalloonTurn = Rot(_balloon.Transform.rotation);
				f.Scale = _balloon.VisualScale;
			}
			if (_snatchPlayed) f.Flags |= FultonView.Caught;
			if (_tether?.Visible == true)
			{
				f.Flags |= FultonView.Line;
				f.Lower = Vec(_lineBottom);
				f.Upper = Vec(_lineTop);
				f.Sway = Vec(_lineSway);
				f.Slack = Mathf.Max(0, _lineSlack);
				if (_via.HasValue)
				{
					f.Flags |= FultonView.Fairlead;
					f.Via = Vec(_via.Value);
				}
				if (_lanyard?.Visible == true && _harness != null)
				{
					f.Flags |= FultonView.Lead;
					f.Ring = Vec(_harness.LineAttach);
				}
			}
			if (_harness?.Rescue is { FromCase: true, Playing: true } live)
			{
				f.Flags |= FultonView.Dressing;
				f.DressFrame = live.CurrentFrame;
				f.DressOrigin = Vec(live.Origin);
				f.DressFacing = Rot(live.Facing);
			}
			else if (!_options.IsCargo && _harness != null &&
				(_harness.Rescue?.Worn == true || _harness.IsOn(_player?.PlayerBones?.Spine3?.Original)))
				f.Flags |= FultonView.Worn;

			if (f.Flags == 0) return;
			if (_kit?.HarnessCase != null && !_options.IsCargo && !_options.LowerInsteadOfExtract &&
			    _options.ExtractionEndpoint != null && f.Has(FultonView.Kit))
				UpdateSeats(f);
			if (!f.Valid) throw new InvalidOperationException($"invalid scene sample at {_clock:0.00}s ({f.Flags})");
			bool reliable = f.Changed(_published) || now >= _nextReliable;
			send(f, reliable);
			_published = f;
			if (reliable) _nextReliable = now + 1f;
		}
		catch (Exception ex)
		{
			// Network presentation must never interrupt the local interaction.
			if (!_sceneWarning) FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator update skipped: {ex.Message}");
			_sceneWarning = true;
		}
	}

	private static V Vec(Vector3 v) => new(v.x, v.y, v.z);
	private static Q Rot(Quaternion q) => new(q.x, q.y, q.z, q.w);
}
