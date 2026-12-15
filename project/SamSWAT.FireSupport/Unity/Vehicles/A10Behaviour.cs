using Comfort.Common;
using Cysharp.Threading.Tasks;
using EFT;
using SamSWAT.FireSupport.ArysReloaded.Utils;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public sealed class A10Behaviour : FireSupportBehaviour
{
	public AudioSource engineSource;
	public AudioClip[] engineSounds;

	[SerializeField] private AudioClip[] gau8Sound;
	[SerializeField] private AudioClip[] gau8ExpSounds;
	[SerializeField] private Transform gau8Transform;
	[SerializeField] private GameObject gau8Particles;
	[SerializeField] private GameObject flareCountermeasure;

	private GameObject _flareCountermeasureInstance;

	/// <summary>The bundle's infrared-countermeasure effect (the Fulton pickup aircraft pops the same flares).</summary>
	internal GameObject FlareCountermeasurePrefab => flareCountermeasure;

	private BetterAudio _betterAudio;
	private FireSupportAudio _fireSupportAudio;

	private VehicleWeapon _weapon;
	private GameWorld _gameWorld;
	private Player _player;
	private string _supportRequestId = string.Empty;
	private string _requesterProfileId = string.Empty;
	private string _projectileOwnerProfileId = string.Empty;
	private bool _visualOnly;
	private int _visualSeed;
	private int _passIndex;
	private A10RuntimeRequestContext _pendingRequestContext;
	private static Material _visualTracerMaterial;

	private const float TOP_SPEED = 180f;
	private const float VISUAL_TRACER_LIFETIME = 0.08f;
	private const float NETWORK_REPLAY_TRACER_LIFETIME = 0.18f;
	private const float FALLBACK_GAU8_TIME_BETWEEN_SHOTS = 0.067f;
	private const float STRIKE_ENGINE_VOLUME = 1f;
	private const float STRIKE_ENGINE_MIN_DISTANCE = 450f;
	private const float STRIKE_ENGINE_MAX_DISTANCE = 5000f;
	private const int GUN_AUDIO_RANGE = 3200;
	private const int IMPACT_AUDIO_RANGE = 1200;
	private float _currentSpeed = A10ShotPlanner.StrafeSpeed;
	private float _bankAt, _returnAt, _turnStarted;
	private Vector3 _scene, _returnDirection, _replayOrigin, _replayForward;
	private bool _waitingForReturn;
	private JetReturnPath _turn;
	private readonly JetTrailDisplay _trails = new();
	internal bool DoublePass { get; set; }

	internal bool CanReturn(string requestId) =>
		_waitingForReturn && _turn != null && JetReturnPath.Matches(_supportRequestId, requestId);

	internal bool MatchesVisual(string requestId, int seed, int pass) =>
		_visualOnly && _supportRequestId == requestId && _visualSeed == seed && _passIndex == pass;

	internal void QueueTrails(A10TracerSegment[] segments, float start, CancellationToken token) =>
		_trails.Queue(segments, start, _replayOrigin, _replayForward, token);

	public override ESupportType SupportType => ESupportType.Strafe;

	public void SetRequestContext(A10RuntimeRequestContext requestContext)
	{
		_pendingRequestContext = requestContext;
	}

	public override void ProcessRequest(
		Vector3 position,
		Vector3 direction,
		Vector3 rotation,
		CancellationToken cancellationToken,
		bool visualOnly = false,
		int visualSeed = 0,
		int passIndex = 0)
	{
		bool returning = DoublePass && passIndex == 1 && CanReturn(_pendingRequestContext?.SupportRequestId);
		string previous = returning ? _supportRequestId : null;
		if (!returning) CleanupTransientObjects();
		_visualOnly = visualOnly;
		A10RuntimeRequestContext requestContext = _pendingRequestContext;
		_pendingRequestContext = null;
		_supportRequestId = requestContext?.SupportRequestId ?? string.Empty;
		_requesterProfileId = requestContext?.RequesterProfileId ?? string.Empty;
		_projectileOwnerProfileId = requestContext?.ProjectileOwnerProfileId ?? _requesterProfileId;
		_visualSeed = visualSeed != 0 ? visualSeed : System.Environment.TickCount;
		if (!_visualOnly && !string.IsNullOrWhiteSpace(_projectileOwnerProfileId))
		{
			try
			{
				_weapon = new VehicleWeapon(
					_projectileOwnerProfileId,
					ItemConstants.GAU8_WEAPON_TPL,
					ItemConstants.GAU8_AMMO_TPL);
			}
			catch (System.Exception ex)
			{
				FireSupportPlugin.LogSource?.LogWarning($"TSC A-10 visual runtime could not create VehicleWeapon owner profile={A10AuthorityDiagnostics.ShortId(_projectileOwnerProfileId)} requester={A10AuthorityDiagnostics.ShortId(_requesterProfileId)}; using existing owner if available. {ex.Message}");
			}
		}

		_passIndex = passIndex;
		_currentSpeed = A10ShotPlanner.StrafeSpeed;
		_replayOrigin = A10ShotPlanner.GetAircraftPositionAtFire(position, direction);
		_replayForward = A10ShotPlanner.GetAircraftForward(direction);
		_waitingForReturn = DoublePass && passIndex == 0;
		if (returning)
		{
			_turn.Confirm(Time.time - _turnStarted);
			FireSupportPlugin.LogSource?.LogInfo($"TSC double pass continuing on jet {GetInstanceID()}.");
		}
		else
		{
			transform.SetPositionAndRotation(A10ShotPlanner.GetOriginalAircraftOrigin(position, direction),
				Quaternion.LookRotation(_replayForward, Vector3.up));
			_flareCountermeasureInstance = flareCountermeasure != null
				? Instantiate(flareCountermeasure, null)
				: null;
			if (_waitingForReturn)
			{
				_scene = position;
				_returnDirection = JetReturnPath.ReturnDirection(direction);
				_bankAt = Time.time + JetReturnPath.OutboundSeconds;
				_returnAt = Time.time + JetReturnPath.Spacing(FireSupportTuningSettings.GetDoubleStrafeSecondPassDelay());
				FireSupportPlugin.LogSource?.LogInfo($"TSC double pass started on jet {GetInstanceID()}.");
			}
		}

		ServiceFilmSubject.Show(ServiceFilmSubject.Kind.Jet, transform, 37f, position, pass: passIndex);
		A10StrikeLifecycle.Begin(_supportRequestId);
		if (returning) A10StrikeLifecycle.Complete(previous);
		RunFlySequence(position, cancellationToken).Forget();
	}

	public override void ManualUpdate()
	{
		Transform t = transform;
		float now = Time.time;
		if (_waitingForReturn && _turn == null && now >= _bankAt)
		{
			_turnStarted = now;
			_turn = new JetReturnPath(t.position, t.forward, _currentSpeed, _scene, _returnDirection, _returnAt - now);
		}

		if (_turn != null)
		{
			bool complete = _turn.Sample(now - _turnStarted, out var p, out var heading, out float bank);
			t.SetPositionAndRotation(p, Quaternion.LookRotation(heading, Vector3.up) * Quaternion.AngleAxis(bank, Vector3.forward));
			if (complete)
			{
				_turn = null;
				if (_waitingForReturn)
				{
					// The second request was cancelled or rejected. Do not invent another pass.
					FireSupportPlugin.LogSource?.LogWarning("TSC double pass expired before return confirmation.");
					ReturnToPool();
					return;
				}
			}
		}
		else
		{
			transform.Translate(0, 0, _currentSpeed * Time.deltaTime, Space.Self);
		}

		if (_trails.Pending)
		{
			_trails.Tick(now, gau8Transform != null ? gau8Transform.position : t.position, t.forward);
		}
		if (_flareCountermeasureInstance != null)
		{
			_flareCountermeasureInstance.transform.position = t.position - t.forward * 6.5f;
			_flareCountermeasureInstance.transform.eulerAngles = new Vector3(90, t.eulerAngles.y, 0);
		}
	}

	protected override void OnAwake()
	{
		_fireSupportAudio = FireSupportAudio.Instance;
		_betterAudio = Singleton<BetterAudio>.Instance;
		if (engineSource != null && _betterAudio != null)
		{
			engineSource.outputAudioMixerGroup = _betterAudio.EnvTechnicalSoundsGroup;
		}

		_gameWorld = Singleton<GameWorld>.Instance;
		_player = _gameWorld?.MainPlayer;
		if (_player == null)
		{
			FireSupportPlugin.LogSource?.LogWarning(
				"TSC A-10 visual runtime initialized without GameWorld.MainPlayer. This is expected on Fika headless; authoritative GAU-8 damage must use the headless executor.");
			_weapon = null;
			HasFinishedInitialization = true;
			return;
		}

		_weapon = new VehicleWeapon(_player.ProfileId, ItemConstants.GAU8_WEAPON_TPL, ItemConstants.GAU8_AMMO_TPL);
		HasFinishedInitialization = true;
	}

	private async UniTaskVoid RunFlySequence(
		Vector3 strafePos,
		CancellationToken cancellationToken)
	{
		try
		{
			await FlySequence(strafePos, cancellationToken);
		}
		catch (System.OperationCanceledException)
		{
			if (this != null && gameObject.activeSelf)
			{
				ReturnToPool();
			}
		}
		catch (System.Exception ex)
		{
			FireSupportPlugin.LogSource?.LogError(
				$"TSC A-10 flight sequence failed requestId={A10AuthorityDiagnostics.ShortId(_supportRequestId)}. {ex}");
			if (this != null && gameObject.activeSelf)
			{
				ReturnToPool();
			}
		}
	}

	private async UniTask FlySequence(Vector3 strafePos, CancellationToken cancellationToken)
	{
		await UniTask.WaitForSeconds(3f, cancellationToken: cancellationToken);

		PlayStrikeFlyoverAudio();
		await UniTask.WaitForSeconds(1f, cancellationToken: cancellationToken);

		// Disable flares
		_flareCountermeasureInstance?.SetActive(false);
		await UniTask.WaitForSeconds(3f, cancellationToken: cancellationToken);

		// Play jet firing voiceover
		_fireSupportAudio.PlayVoiceover(EVoiceoverType.JetFiring);
		await UniTask.WaitForSeconds(1f, cancellationToken: cancellationToken);

		// Fire GAU8
		Gau8Sequence(strafePos, cancellationToken).Forget();

		if (_gameWorld?.IsMainPlayerAlive() != true || _player?.CameraPosition == null)
		{
			ReturnToPool();
			return;
		}

		await UniTask.WaitForSeconds(5f, cancellationToken: cancellationToken);

		if (_gameWorld?.IsMainPlayerAlive() != true || _player?.CameraPosition == null)
		{
			ReturnToPool();
			return;
		}

		// Enable flares
		_flareCountermeasureInstance?.SetActive(true);
		await UniTask.WaitForSeconds(8f, cancellationToken: cancellationToken);

		if (_waitingForReturn)
		{
			// Remain leased through the turn. Only the last pass says goodbye.
			_flareCountermeasureInstance?.SetActive(false);
			return;
		}

		// Play jet leaving voiceover
		_fireSupportAudio.PlayVoiceover(EVoiceoverType.JetLeaving);
		await UniTask.WaitForSeconds(4f, cancellationToken: cancellationToken);

		// Play strafe over voiceover
		_fireSupportAudio.PlayVoiceover(EVoiceoverType.StationStrafeEnd);
		await UniTask.WaitForSeconds(4f, cancellationToken: cancellationToken);

		ReturnToPool();
	}

	protected override void OnDisable()
	{
		DoublePass = false;
		string completedRequestId = _supportRequestId;
		CleanupTransientObjects();
		_supportRequestId = string.Empty;
		_requesterProfileId = string.Empty;
		_projectileOwnerProfileId = string.Empty;
		_pendingRequestContext = null;
		base.OnDisable();
		A10StrikeLifecycle.Complete(completedRequestId);
	}

	private void OnDestroy()
	{
		CleanupTransientObjects();
	}

	private void CleanupTransientObjects()
	{
		_turn = null;
		_waitingForReturn = false;
		_trails.Clear();
		if (_flareCountermeasureInstance != null)
		{
			DestroyImmediate(_flareCountermeasureInstance);
			_flareCountermeasureInstance = null;
		}

		if (engineSource != null)
		{
			engineSource.Stop();
		}

		if (gau8Particles != null)
		{
			gau8Particles.SetActive(false);
		}
	}

	private void PlayStrikeFlyoverAudio()
	{
		if (engineSource == null || engineSounds == null || engineSounds.Length == 0)
		{
			FireSupportPlugin.LogSource?.LogWarning("TSC A-10 strike flyover audio unavailable: engine source or clips are missing.");
			return;
		}

		AudioClip clip = engineSounds.GetRandomClip();
		if (clip == null)
		{
			FireSupportPlugin.LogSource?.LogWarning("TSC A-10 strike flyover audio unavailable: selected engine clip is null.");
			return;
		}

		// Strike playback is deliberately independent from the quiet, one-shot UAV loiter audio.
		engineSource.Stop();
		engineSource.clip = clip;
		engineSource.playOnAwake = false;
		engineSource.loop = false;
		engineSource.mute = false;
		engineSource.volume = STRIKE_ENGINE_VOLUME;
		engineSource.spatialBlend = 1f;
		engineSource.rolloffMode = AudioRolloffMode.Logarithmic;
		engineSource.minDistance = STRIKE_ENGINE_MIN_DISTANCE;
		engineSource.maxDistance = STRIKE_ENGINE_MAX_DISTANCE;
		if (_betterAudio != null)
		{
			engineSource.outputAudioMixerGroup = _betterAudio.EnvTechnicalSoundsGroup;
		}

		engineSource.time = 0f;
		engineSource.Play();
		FireSupportPlugin.LogSource?.LogInfo(
			$"TSC A-10 strike flyover audio started clip={clip.name} volume={engineSource.volume:0.00} loop={engineSource.loop} minDistance={engineSource.minDistance:0} maxDistance={engineSource.maxDistance:0}.");
	}

	private async UniTaskVoid Gau8Sequence(Vector3 strafePos, CancellationToken cancellationToken)
	{
		float timeBetweenShots = GetGau8TimeBetweenShots();
		List<A10TracerSegment> shotPlan = BuildGau8ShotPlan(strafePos, timeBetweenShots);
		bool networkTracerAuthority = A10TracerNetworking.IsNetworkAuthorityActive;
		float fireStartNetworkTime = Time.time;
		if (shotPlan.Count > 0)
		{
			A10TracerSegment firstShot = shotPlan[0];
			A10TracerSegment lastShot = shotPlan[shotPlan.Count - 1];
			FireSupportPlugin.LogSource?.LogInfo(
				$"TSC A-10 ballistic shot plan requestId={A10AuthorityDiagnostics.ShortId(_supportRequestId)} pass={_passIndex} seed={_visualSeed} shots={shotPlan.Count} valid={shotPlan.Count(static shot => shot.IsValid)} muzzleFirst={A10AuthorityDiagnostics.FormatVector(firstShot.ProjectileOrigin)} muzzleLast={A10AuthorityDiagnostics.FormatVector(lastShot.ProjectileOrigin)} intendedFirst={A10AuthorityDiagnostics.FormatVector(firstShot.IntendedImpact)} predictedFirst={A10AuthorityDiagnostics.FormatVector(firstShot.TracerEnd)} predictedLast={A10AuthorityDiagnostics.FormatVector(lastShot.TracerEnd)} flightFirst={firstShot.FlightTimeSeconds:0.000}s flightLast={lastShot.FlightTimeSeconds:0.000}s muzzleTravel={Vector3.Distance(firstShot.ProjectileOrigin, lastShot.ProjectileOrigin):0.0}m");
		}

		if (!_visualOnly && networkTracerAuthority && shotPlan.Count > 0)
		{
			A10TracerSegment[] segments = shotPlan.Where(static segment => segment.IsValid).ToArray();
			if (segments.Length > 0)
			{
				var burst = new A10TracerBurst(
					A10TracerNetworking.NextBurstId(),
					_supportRequestId,
					_visualSeed,
					_passIndex,
					fireStartNetworkTime,
					segments);
				A10TracerNetworking.PublishBurst(burst);
			}
		}

		if (!_visualOnly && _weapon == null)
		{
			FireSupportPlugin.LogSource?.LogWarning(
				"TSC A-10 visual runtime cannot fire authoritative GAU-8 damage because no VehicleWeapon is available.");
		}

		if (_visualOnly && !networkTracerAuthority)
		{
			QueueTrails(shotPlan.ToArray(), fireStartNetworkTime, cancellationToken);
		}

		if (!_visualOnly || !networkTracerAuthority)
		{
			ScheduleImpactAudio(shotPlan, fireStartNetworkTime, cancellationToken);
		}

		bool gunCueStarted = false;
		int shotIndex = -1;
		foreach (A10TracerSegment shot in shotPlan)
		{
			shotIndex++;
			if (!shot.IsValid) continue;
			if (cancellationToken.IsCancellationRequested || _gameWorld?.IsMainPlayerAlive() == false)
			{
				break;
			}

			float waitSeconds = fireStartNetworkTime + shot.DelaySeconds - Time.time;
			if (waitSeconds > 0f)
			{
				await UniTask.WaitForSeconds(waitSeconds, cancellationToken: cancellationToken);
			}

			if (!gunCueStarted)
			{
				gunCueStarted = true;
				gau8Particles?.SetActive(true);
				if (gau8Sound is { Length: > 0 })
				{
					PlayStrikeCue(shot.ProjectileOrigin, gau8Sound.GetRandomClip(), Time.time, GUN_AUDIO_RANGE, 2f, cancellationToken).Forget();
				}
			}

			if (!_visualOnly && _weapon != null)
			{
				var bullet = _weapon.FireProjectile(shot.ProjectileOrigin, shot.ProjectileDirection);
				if (shotIndex == 0 || shotIndex == shotPlan.Count / 2 || shotIndex == shotPlan.Count - 1)
				{
					A10ShotDiagnostics.Observe(bullet, shot, _supportRequestId, _passIndex, shotIndex, cancellationToken);
				}
			}
		}

		gau8Particles?.SetActive(false);
		AccelerateSequence(cancellationToken).Forget();
	}

	internal void ScheduleImpactAudio(IReadOnlyList<A10TracerSegment> segments, float fireStart, CancellationToken cancellationToken)
	{
		if (gau8ExpSounds is { Length: > 0 } && A10AudioTiming.TryFindFirstImpact(segments, out A10TracerSegment firstImpact))
		{
			float sceneTime = fireStart + firstImpact.ImpactDelaySeconds;
			ServiceFilmSubject.CueGround(transform, firstImpact.TracerEnd, sceneTime);
			PlayStrikeCue(firstImpact.TracerEnd, gau8ExpSounds.GetRandomClip(), sceneTime,
				IMPACT_AUDIO_RANGE, 1f, cancellationToken).Forget();
		}
	}

	private static async UniTaskVoid PlayStrikeCue(Vector3 emitter, AudioClip clip, float emissionTime,
		int range, float volume, CancellationToken cancellationToken)
	{
		try
		{
			GameWorld world = Singleton<GameWorld>.Instance;
			if (clip == null || world?.IsMainPlayerAlive() != true || cancellationToken.IsCancellationRequested)
			{
				return;
			}

			float untilEmission = emissionTime - Time.time;
			if (untilEmission > 0f)
			{
				await UniTask.WaitForSeconds(untilEmission, cancellationToken: cancellationToken);
			}

			BetterAudio audio = Singleton<BetterAudio>.Instance;
			Transform listener = audio?.ListenerTransform ?? world.MainPlayer?.CameraPosition;
			if (audio == null || listener == null || !ReferenceEquals(Singleton<GameWorld>.Instance, world))
			{
				return;
			}

			float distance = Vector3.Distance(emitter, listener.position);
			if (!(distance <= range))
			{
				return;
			}

			float arrival = A10AudioTiming.ArrivalTime(emissionTime, distance);
			float untilArrival = arrival - Time.time;
			if (untilArrival > 0f)
			{
				await UniTask.WaitForSeconds(untilArrival, cancellationToken: cancellationToken);
			}

			if (!cancellationToken.IsCancellationRequested && audio != null && listener != null &&
			    ReferenceEquals(Singleton<GameWorld>.Instance, world) && world.IsMainPlayerAlive())
			{
				audio.PlayAtPoint(emitter, clip, Vector3.Distance(emitter, listener.position),
					BetterAudio.AudioSourceGroupType.Gunshots, range, volume);
			}
		}
		catch (System.OperationCanceledException)
		{
		}
		catch (System.Exception ex)
		{
			FireSupportPlugin.LogSource?.LogWarning($"TSC A-10 sound skipped. {ex.Message}");
		}
	}

	private List<A10TracerSegment> BuildGau8ShotPlan(
		Vector3 strafePos,
		float timeBetweenShots)
	{
		Transform muzzle = gau8Transform != null ? gau8Transform : transform;
		Vector3 aircraftForward = A10ShotPlanner.NormalizeAircraftForward(transform.forward);
		IReadOnlyList<Vector3> impactPlan = A10ShotPlanner.BuildImpactPlan(
			strafePos,
			aircraftForward,
			_visualSeed);
		using A10EftTrajectoryEvaluator trajectoryEvaluator = _weapon != null
			? _weapon.CreateTrajectoryEvaluator()
			: VehicleWeapon.CreateGau8VisualTrajectoryEvaluator();
		return A10ShotPlanner.BuildMovingMuzzlePlan(
			muzzle.position,
			aircraftForward,
			impactPlan,
			timeBetweenShots,
			trajectoryEvaluator);
	}

	private float GetGau8TimeBetweenShots()
	{
		return _weapon != null ? _weapon.timeBetweenShots : FALLBACK_GAU8_TIME_BETWEEN_SHOTS;
	}

	private async UniTaskVoid AccelerateSequence(CancellationToken cancellationToken)
	{
		const float acceleration = 5.38f;

		while (!cancellationToken.IsCancellationRequested && _currentSpeed < TOP_SPEED)
		{
			await UniTask.NextFrame(PlayerLoopTiming.Update, cancellationToken);
			_currentSpeed += acceleration * Time.deltaTime;
		}
	}

	public static void RenderVisualTracerSegment(A10TracerSegment segment, bool prominentReplay = false)
	{
		if (!segment.IsValid)
		{
			return;
		}

		GameObject tracerObject = new GameObject("A10 Visual Tracer");
		AddTracerLine(
			tracerObject,
			segment.TracerStart,
			segment.TracerEnd,
			prominentReplay ? 0.095f : 0.045f,
			prominentReplay ? 0.024f : 0.012f);
		Destroy(tracerObject, prominentReplay ? NETWORK_REPLAY_TRACER_LIFETIME : VISUAL_TRACER_LIFETIME);
	}

	internal static LineRenderer AddTracerLine(
		GameObject tracerObject,
		Vector3 start,
		Vector3 end,
		float startWidth,
		float endWidth)
	{
		LineRenderer lineRenderer = tracerObject.AddComponent<LineRenderer>();
		lineRenderer.useWorldSpace = true;
		lineRenderer.positionCount = 2;
		lineRenderer.alignment = LineAlignment.View;
		lineRenderer.numCapVertices = 2;
		lineRenderer.numCornerVertices = 0;
		lineRenderer.textureMode = LineTextureMode.Stretch;
		lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
		lineRenderer.receiveShadows = false;
		lineRenderer.widthMultiplier = 1f;
		lineRenderer.startWidth = startWidth;
		lineRenderer.endWidth = endWidth;
		lineRenderer.sharedMaterial = GetVisualTracerMaterial();
		lineRenderer.SetPosition(0, start);
		lineRenderer.SetPosition(1, end);
		SetTracerColor(lineRenderer, 1f);
		return lineRenderer;
	}

	private static void SetTracerColor(LineRenderer lineRenderer, float alpha)
	{
		if (lineRenderer == null)
		{
			return;
		}

		lineRenderer.startColor = new Color(1f, 0.72f, 0.25f, alpha * 0.72f);
		lineRenderer.endColor = new Color(1f, 0.36f, 0.08f, alpha * 0.12f);
	}

	private static Material GetVisualTracerMaterial()
	{
		if (_visualTracerMaterial != null)
		{
			return _visualTracerMaterial;
		}

		Shader shader = Shader.Find("Sprites/Default")
			?? Shader.Find("Particles/Standard Unlit")
			?? Shader.Find("Unlit/Color")
			?? Shader.Find("Sprites/Default")
			?? Shader.Find("Hidden/Internal-Colored");

		_visualTracerMaterial = new Material(shader)
		{
			color = new Color(1f, 0.7f, 0.2f, 1f)
		};
		ConfigureTransparentMaterial(_visualTracerMaterial);

		return _visualTracerMaterial;
	}

	private static void ConfigureTransparentMaterial(Material material)
	{
		if (material == null)
		{
			return;
		}

		if (material.HasProperty("_SrcBlend"))
		{
			material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
		}

		if (material.HasProperty("_DstBlend"))
		{
			material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
		}

		if (material.HasProperty("_Cull"))
		{
			material.SetInt("_Cull", (int)CullMode.Off);
		}

		if (material.HasProperty("_ZWrite"))
		{
			material.SetInt("_ZWrite", 0);
		}

		material.renderQueue = 3000;
	}
}
