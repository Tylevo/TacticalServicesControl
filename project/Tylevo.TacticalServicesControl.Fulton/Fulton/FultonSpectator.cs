using Comfort.Common;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Sample once in Update so the local carrier, remote skins, rope and plane all see the
// same clock. Draw after RemoteArmPresenter has written its visual-only skeleton.
[DefaultExecutionOrder(11000)]
internal sealed class FultonSpectator : MonoBehaviour
{
	private View _view;
	private int _failed;
	private FultonSceneFrame _sample;

	private void Update()
	{
		int remoteVersion = FultonSceneSync.TakeVersionMismatch();
		if (remoteVersion != 0)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton protocol mismatch: host {remoteVersion}, local {FultonSceneFrame.Version}.");
			FultonSequence.Warn("Fulton sync unavailable. Install the same TSC client patch on both PCs.");
		}
		_sample = FultonSceneSync.Sample(Time.unscaledDeltaTime);
		if (_sample != null && _sample.Stream == _view?.Stream && FultonSequence.Active == null &&
		    Singleton<GameWorld>.Instance != null) _view.TickGuest(_sample);
	}

	private void LateUpdate()
	{
		var f = _sample;
		if (FultonSequence.Active != null) FultonSequence.Active.DrawTeammates(Time.deltaTime);
		if (f == null || Singleton<GameWorld>.Instance == null || FultonSequence.Active != null)
		{
			Clear();
			if (f == null) _failed = 0;
			return;
		}
		if (_failed == f.Stream) return;
		try
		{
			if (_view == null || _view.Stream != f.Stream)
			{
				Clear();
				_view = new View(f.Stream);
				FireSupportPlugin.LogSource?.LogInfo($"TSC Fulton spectator started scene {f.Stream} at {f.Clock:0.00}s.");
			}
			_view.Draw(f, Time.deltaTime);
		}
		catch (Exception ex)
		{
			_failed = f.Stream;
			FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator stopped: {ex}");
			Clear();
		}
	}

	private void OnDestroy() => Clear();

	private void Clear()
	{
		if (_view == null) return;
		var previous = _view;
		_view = null;
		previous.Dispose();
	}

	private static Vector3 U(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
	private static Quaternion U(System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

	private sealed class View : IDisposable
	{
		internal readonly int Stream;
		private FultonAircraft _plane;
		private FultonKitProp _kit;
		private IFultonChute _chute;
		private FultonBalloonProp _balloon;
		private FultonBalloonLights _lamps;
		private FultonLaunchPuff _puff;
		private FultonTether _rope, _lead;
		private FultonLineTailProp _tail;
		private AudioSource _hiss;
		private int _passes, _flares;
		private float _darkness, _nextLight, _nextSearch;
		private bool _opened, _launched, _caught, _clipped, _skipHarness, _skipChute, _skipLights;
		private Player _rider;
		private FultonRescueHarness _vest;
		private Transform _vestPelvis;
		private FultonGuest _guest;
		private readonly FultonTeammates _others = new();
		private bool _skipGuest;
		internal void TickGuest(FultonSceneFrame frame)
		{
			if (_guest == null || _skipGuest) return;
			try { _guest.Tick(frame); }
			catch (Exception ex)
			{
				_skipGuest = true;
				_guest.Dispose();
				FireSupportPlugin.LogSource?.LogWarning($"TSC shared Fulton stopped: {ex}");
			}
		}

		internal View(int stream)
		{
			Stream = stream;
			FultonA10Assets.Preload();
		}

		internal void Draw(FultonSceneFrame f, float dt)
		{
			if (f.Has(FultonView.Plane)) Fly(f);
			if (f.Has(FultonView.Kit)) Kit(f);
			if (f.Has(FultonView.Balloon))
			{
				var at = U(f.Balloon);
				_balloon ??= new FultonBalloonProp(at, U(f.BalloonTurn));
				_balloon.SetScale(f.Scale);
				_balloon.Place(at, U(f.BalloonTurn));
			}
			DrawLines(f, dt);
			if (_balloon != null)
			{
				bool attached = f.Has(FultonView.Line) && !f.Has(FultonView.Released);
				_balloon.PlaceFlags(attached ? _rope : null, U(f.Wind), f.Clock);
				if (f.Has(FultonView.Lamps) && !_skipLights) Lights(attached);
			}
			if (!_skipHarness && (f.Has(FultonView.Worn) || f.Has(FultonView.Dressing)))
			{
				try { Dress(f); }
				catch (Exception ex)
				{
					_skipHarness = true;
					FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator vest unavailable: {ex.Message}");
					_vest?.Dispose();
					_vest = null;
				}
			}
			else if (_vest != null)
			{
				_vest.Dispose();
				_vest = null;
			}
			if (_kit?.HarnessCase != null && f.Team != null)
			{
				var local = Singleton<GameWorld>.Instance?.MainPlayer;
				_others.Draw(f, _kit, dt, local?.ProfileId, _rope);
				if (!_skipGuest && local != null && local.ProfileId != f.Owner)
				{
					try
					{
						_guest ??= new FultonGuest(local, _kit, f);
						_guest.Draw(f, _rope, dt);
					}
					catch (Exception ex)
					{
						_skipGuest = true;
						_guest?.Dispose();
						FireSupportPlugin.LogSource?.LogWarning($"TSC shared Fulton stopped: {ex}");
					}
				}
			}
			else if (_guest != null)
			{
				_guest.Dispose();
				_guest = null;
			}
			_puff?.Tick(dt);
		}

		private void Fly(FultonSceneFrame f)
		{
			if (_plane == null)
			{
				_plane = FultonAircraft.Create((FultonAirframeKind)f.Kind);
				_plane.PlaceByCatchPoint(U(f.Plane), U(f.Heading));
				_plane.SetEngineAudible(true);
			}
			else _plane.PlaceByCatchPoint(U(f.Plane), U(f.Heading));
			_plane.SetLandingLights(f.Has(FultonView.LandingLights));
			if (f.Passes > _passes && (FultonA10Assets.IsLoaded || f.PassAge >= 2f))
			{
				_plane.PlayFlyby(f.PassAge, f.Passes - 1);
				_passes = f.Passes;
			}
			if (f.Flares > _flares)
			{
				_flares = f.Flares;
				if (f.FlareAge < .6f) _plane.PopFlares();
			}
		}

		private void Kit(FultonSceneFrame f)
		{
			if (_kit == null)
			{
				_kit = new FultonKitProp(U(f.Kit), U(f.KitTurn));
				if (f.Side != 0)
				{
					try
					{
						FultonRescueHarness.PreloadCase();
						_kit.HarnessCase = FultonHarnessCase.ForObserver(_kit.Root.transform, f.Side, f.Step, f.Has(FultonView.Drop));
					}
					catch (Exception ex)
					{
						FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator case unavailable: {ex.Message}");
					}
				}
			}
			_kit.Place(U(f.Kit), U(f.KitTurn));
			var bag = _kit.HarnessCase;
			if (f.Has(FultonView.Landed)) bag?.Land(f.Landed);
			if (f.Has(FultonView.Drop) && !_skipChute)
			{
				try
				{
					if (_chute == null)
					{
						if (f.Has(FultonView.NativeChute)) _chute = FultonNativeChute.TryCreate(_kit.Footprint);
						_chute ??= new FultonChuteProp();
						_chute.SetVisible(true);
					}
					_chute.Pose(new FultonChutePose(_kit.LiftPoint, U(f.KitTurn), U(f.Velocity), U(f.Away),
						f.Open, f.Collapse, f.Opening, f.Landed));
				}
				catch (Exception ex)
				{
					_skipChute = true;
					FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator canopy unavailable: {ex.Message}");
				}
			}
			_kit.SetHandlePulled(f.Pull);
			_kit.ShowLaunch(f.LaunchAge);
			bag?.Open(f.CaseTime);
			if (bag?.PackedVest != null)
				bag.PackedVest.SetActive(!f.Has(FultonView.Worn) && !(f.Has(FultonView.Dressing) && (_vest != null || f.DressFrame > 112)));
			if (!_opened && f.Has(FultonView.Hiss))
			{
				_opened = true;
				if (!f.Has(FultonView.Fired)) _hiss = FultonSounds.Play(_kit.Root, FultonSounds.HeliumHiss, .5f, 1.5f, 35f);
			}
			if (!_launched && f.Has(FultonView.Fired))
			{
				_launched = true;
				if (_hiss != null) _hiss.Stop();
				if (f.LaunchAge < .65f)
				{
					FultonSounds.Play(_kit.Root, FultonSounds.Launch, 1f, 2.5f, 140f);
					_puff = FultonLaunchPuff.Create(_kit.BalloonStow, U(f.Wind));
				}
			}
			if (!_clipped && f.Has(FultonView.Clip))
			{
				_clipped = true;
				if (f.ClipSide > 0) _kit.TryTakeClip(f.ClipSide - 1, out _, out _);
				if (!f.Has(FultonView.Caught)) FultonSounds.Play(_kit.Root, FultonSounds.CarabinerClick, .9f, .6f, 25f, .7f);
			}
		}

		private void DrawLines(FultonSceneFrame f, float dt)
		{
			if (f.Has(FultonView.Caught) && !_caught)
			{
				_caught = true;
				_rope?.Snatch(1f);
				if (_kit != null)
				{
					FultonSounds.Play(_kit.Root, FultonSounds.Snatch, 1f, 4f, 90f);
					_tail = new FultonLineTailProp(_kit.TakeSpares(U(f.Lower)));
				}
			}
			if (f.Has(FultonView.Line))
			{
				_rope ??= new FultonTether();
				_rope.Draw(U(f.Lower), U(f.Upper), f.Slack, U(f.Sway), dt, f.Has(FultonView.Fairlead) ? U(f.Via) : (Vector3?)null);
				if (_tail != null && _kit != null)
					_tail.Tick(U(f.Lower), _kit.LineOrigin, U(f.Wind), _kit.Position.y, dt);
			}
			else
			{
				if (_rope != null) _rope.Visible = false;
				_tail?.Hide();
			}
			if (_kit != null && f.Has(FultonView.Lead))
			{
				_lead ??= new FultonTether();
				_lead.Draw(U(f.Ring), _kit.LineOrigin, .12f, Vector3.zero, dt);
			}
			else if (_lead != null) _lead.Visible = false;
		}

		private void Lights(bool attached)
		{
			try
			{
				_lamps ??= FultonBalloonLights.Create(_balloon, Vector3.up * (FultonBalloonProp.CrownAbove + .12f),
					Vector3.down * (FultonBalloonProp.NeckBelow + .08f));
				if (Time.time >= _nextLight)
				{
					_darkness = FultonWeather.Darkness();
					_nextLight = Time.time + 5f;
				}
				_lamps?.Tick(Time.time, _darkness, attached ? _rope : null, Camera.main);
			}
			catch (Exception ex)
			{
				_skipLights = true;
				FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator lamps unavailable: {ex.Message}");
			}
		}

		private void Dress(FultonSceneFrame f)
		{
			if (_rider == null)
			{
				if (Time.time < _nextSearch) return;
				_nextSearch = Time.time + .25f;
				foreach (Player other in Singleton<GameWorld>.Instance.AllAlivePlayersList)
				{
					if (other == null || other.IsYourPlayer || other.IsAI || other.ProfileId != f.Owner) continue;
					_rider = other;
					break;
				}
			}
			if (_rider == null || !_rider.gameObject.activeInHierarchy) return;
			var body = RemoteArmPresenter.VisualBones(_rider);
			var pelvis = body != null ? body[0] : _rider.PlayerBones?.Pelvis?.Original;
			if (_vest != null && _vestPelvis != pelvis)
			{
				_vest.Dispose();
				_vest = null;
			}
			if (_vest == null)
			{
				var bones = new Transform[FultonSkeleton.Count];
				bones[(int)FultonBone.Pelvis] = _vestPelvis = pelvis;
				for (int i = 1; i < bones.Length; i++)
				{
					var bone = (FultonBone)i;
					var parent = bones[(int)FultonSkeleton.Parent(bone)];
					if (parent != null) bones[i] = parent.Find(FultonSkeleton.Name(bone));
				}
				if (bones[(int)FultonBone.Spine3] == null) return;
				_vest = FultonRescueHarness.Create(_rider, bones, f.Side != 0);
			}
			if (f.Has(FultonView.Worn))
			{
				FultonTeammates.Anchor(_rider, body, f, -1);
				_vest.Finish();
				_vest.Update();
			}
			else if (_vest.FromCase)
			{
				// Match the cloth to the same sample as the hands when both
				// channels are present. The scene stream is buffered separately.
				var pose = RemoteArmPresenter.LastPose(_rider);
				if (pose != null && pose.Dress >= 0)
					_vest.DrawCase(pose.Dress, _rider.Position + U(pose.Origin), U(pose.Facing), pose.Left);
				else _vest.DrawCase(f.DressFrame, U(f.DressOrigin), U(f.DressFacing), f.Side < 0);
				_kit?.HarnessCase?.PackedVest?.SetActive(false);
			}
		}

		public void Dispose()
		{
			foreach (var prop in new IDisposable[] { _guest, _others, _vest, _tail, _lead, _rope, _lamps, _balloon, _puff, _chute, _kit, _plane })
			{
				try { prop?.Dispose(); }
				catch (Exception ex) { FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spectator cleanup: {ex.Message}"); }
			}
		}
	}
}
