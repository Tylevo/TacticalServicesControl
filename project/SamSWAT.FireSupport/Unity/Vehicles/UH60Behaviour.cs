using Comfort.Common;
using Cysharp.Threading.Tasks;
using EFT;
using JetBrains.Annotations;
using SamSWAT.FireSupport.ArysReloaded.Utils;
using System;
using System.Threading;
using UnityEngine;
using UnityEngine.Audio;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

public sealed class UH60Behaviour : FireSupportBehaviour
{
	private const float RemoteCargoDepartureFallbackSeconds = 600f;
	private const float CargoDeparturePublishRetrySeconds = 0.5f;
	private const int CargoDeparturePublishMaxAttempts = 5;
	private static readonly int s_flySpeedMultiplier = Animator.StringToHash("FlySpeedMultiplier");
	private static readonly int s_flyAway = Animator.StringToHash("FlyAway");

	[SerializeField] private Animator helicopterAnimator;
	[SerializeField] private AnimationCurve volumeCurve;
	public AudioSource engineCloseSource;
	public AudioSource engineDistantSource;
	public AudioSource rotorsCloseSource;
	public AudioSource rotorsDistantSource;

	private CancellationToken _cancellationToken;
	private CancellationTokenSource _requestCts;
	private GameWorld _gameWorld;
	private ESupportType _requestSupportType = ESupportType.Extract;
	private HelicopterTimingSnapshot _timingSnapshot;
	private bool _hasTimingSnapshot;
	private bool _allowLocalServicePoint = true;
	private GameObject _landingPoint;
	private CargoHoist _cargoLoad;
	private HoistObserver _hoistObserver;
	private TeamHoistSession _teamHoist;
	private CargoCase _cargoCase;
	private bool _returningToPool;
	private bool _cargoDepartureRequested;
	private bool _cargoDeparturePublished;
	private bool _cargoTransferSucceeded;
	private int _cargoDeparturePublishAttempts;
	private float _nextCargoDeparturePublishTime;
	private string _pendingCargoDepartureRequesterProfileId =
		string.Empty;
	private bool _pendingCargoDepartureSuccessfulTransfer;
	private string _supportRequestId = string.Empty;
	private int _requestGeneration;
	private RotorWashEffect _rotorWash;
	private bool _rotorWashFailed;

	// All UH-60 products reuse the existing Extract prefab pool. Product
	// behavior is selected from _requestSupportType after the asset is leased.
	// A covered extraction keeps the Escort type: it flies and extracts like
	// Extract, and the optional HH-60 add-on reads the type to cover the pickup.
	public override ESupportType SupportType => ESupportType.Extract;

	public override void ProcessRequest(
		Vector3 position,
		Vector3 direction,
		Vector3 rotation,
		CancellationToken cancellationToken,
		bool visualOnly = false,
		int visualSeed = 0,
		int passIndex = 0)
	{
		_requestGeneration++;
		EndActiveFlight();
		_requestCts =
			CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		_cancellationToken = _requestCts.Token;
		_returningToPool = false;
		if (!_hasTimingSnapshot)
		{
			SetRequestTiming(
				_requestSupportType,
				null,
				allowLocalServicePoint: true,
				supportRequestId: string.Empty);
		}

		if (_requestSupportType == ESupportType.PriorityExfil && !Application.isBatchMode)
			_cargoCase = CargoCase.Prepare();
		if (!_allowLocalServicePoint && !Application.isBatchMode && !string.IsNullOrEmpty(_supportRequestId) &&
		    _requestSupportType != ESupportType.PriorityExfil)
		{
			_hoistObserver = new HoistObserver(_supportRequestId, transform, _gameWorld);
			_teamHoist = new TeamHoistSession(_supportRequestId, transform, _gameWorld,
				_timingSnapshot.ExtractTimeSeconds, _timingSnapshot.WaitTimeSeconds, _cancellationToken);
		}
		Transform heliTransform = transform;
		heliTransform.position = position;
		heliTransform.eulerAngles = rotation;
		if (ServiceFilmSubject.Listening)
		{
			ServiceFilmSubject.Kind kind = _requestSupportType switch
			{
				ESupportType.PriorityExfil => ServiceFilmSubject.Kind.Cargo,
				ESupportType.Escort => ServiceFilmSubject.Kind.Escort,
				_ => ServiceFilmSubject.Kind.Helicopter
			};
			ServiceFilmSubject.Show(kind, HoistExtractionPoint.FindBody(heliTransform) ?? heliTransform, 29f, position, .7f);
		}
		helicopterAnimator.SetFloat(s_flySpeedMultiplier, _timingSnapshot.SpeedMultiplier);
		TscHh60Visual.Hh60Controller.BeginRequest(this, _requestSupportType == ESupportType.Escort,
			_allowLocalServicePoint, visualOnly, _cancellationToken, _timingSnapshot.SpeedMultiplier, _supportRequestId);
	}

	public void SetRequestTiming(
		ESupportType supportType,
		HelicopterTimingSnapshot? timingSnapshot,
		bool allowLocalServicePoint,
		string supportRequestId = "")
	{
		_requestSupportType = supportType switch
		{
			ESupportType.PriorityExfil => ESupportType.PriorityExfil,
			ESupportType.Escort => ESupportType.Escort,
			_ => ESupportType.Extract
		};
		_timingSnapshot = timingSnapshot ??
			FireSupportTuningSettings.CaptureHelicopterTiming(_requestSupportType);
		_allowLocalServicePoint = allowLocalServicePoint;
		_supportRequestId = supportRequestId?.Trim() ?? string.Empty;
		_cargoDepartureRequested = false;
		_cargoDeparturePublished = false;
		_cargoTransferSucceeded = false;
		_cargoDeparturePublishAttempts = 0;
		_nextCargoDeparturePublishTime = 0f;
		_pendingCargoDepartureRequesterProfileId = string.Empty;
		_pendingCargoDepartureSuccessfulTransfer = false;
		if (_requestSupportType == ESupportType.PriorityExfil &&
		    Uh60CargoDepartureNetworking.TryGetRemoteDeparture(
			    _supportRequestId,
			    out bool successfulTransfer))
		{
			_cargoDepartureRequested = true;
			_cargoTransferSucceeded = successfulTransfer;
		}
		_hasTimingSnapshot = true;
	}

	public override void ManualUpdate()
	{
		if (_cancellationToken.IsCancellationRequested ||
		    !_gameWorld.IsMainPlayerAlive())
		{
			ReturnToPoolSafely();
			return;
		}

		RetryPendingCargoDeparturePublication();
		CrossFadeAudio();
		TickRotorWash();
	}

	// The rotor wash is a visual only: a fault in it must never stop the helicopter.
	private void TickRotorWash()
	{
		if (_rotorWashFailed)
		{
			return;
		}

		try
		{
			_rotorWash ??= new RotorWashEffect(transform);
			_rotorWash.Tick(Time.deltaTime);
		}
		catch (Exception ex)
		{
			_rotorWashFailed = true;
			_rotorWash?.Dispose();
			_rotorWash = null;
			FireSupportPlugin.LogSource?.LogWarning($"TSC rotor wash stopped after an error: {ex}");
		}
	}

	protected override void OnAwake()
	{
		_gameWorld = Singleton<GameWorld>.Instance;

		AudioMixerGroup outputAudioMixerGroup = Singleton<BetterAudio>.Instance.EnvTechnicalSoundsGroup;
		engineCloseSource.outputAudioMixerGroup = outputAudioMixerGroup;
		engineDistantSource.outputAudioMixerGroup = outputAudioMixerGroup;
		rotorsCloseSource.outputAudioMixerGroup = outputAudioMixerGroup;
		rotorsDistantSource.outputAudioMixerGroup = outputAudioMixerGroup;
		Uh60CargoDepartureNetworking.RemoteDepartureReceived +=
			OnRemoteCargoDepartureReceived;

		TscHh60Visual.Hh60Controller.Attach(this);
		HasFinishedInitialization = true;
	}

	private void CrossFadeAudio()
	{
		if (!_gameWorld.IsMainPlayerAlive())
		{
			return;
		}

		float distance = Vector3.Distance(_gameWorld.MainPlayer.CameraPosition.position,
			rotorsCloseSource.transform.position);
		float volume = volumeCurve.Evaluate(distance);

		rotorsCloseSource.volume = Mathf.Clamp01(volume);
		engineCloseSource.volume = Mathf.Clamp01(volume - 0.2f);
		rotorsDistantSource.volume = Mathf.Clamp01(1 - volume);
		engineDistantSource.volume = Mathf.Clamp01(1 - volume);
	}

	[UsedImplicitly]
	private async UniTaskVoid OnHelicopterArrive()
	{
		int requestGeneration = _requestGeneration;
		CancellationToken requestCancellationToken = _cancellationToken;
		HelicopterTimingSnapshot timingSnapshot = _timingSnapshot;
		ESupportType requestSupportType = _requestSupportType;
		bool allowLocalServicePoint = _allowLocalServicePoint;
		GameObject requestLandingPoint = null;
		HeliCargoTransferPoint requestCargoTransferPoint = null;
		HoistExtractionPoint requestHoist = null;
		try
		{
			FireSupportAudio.Instance.PlayVoiceover(EVoiceoverType.SupportHeliPickingUp);
			DestroyLandingPoint();
			CargoHoist load = null;
			if (requestSupportType == ESupportType.PriorityExfil)
			{
				// Observers see the same lowering and return, but only the requester
				// below gets an interaction trigger or a transfer controller.
				if (_cargoLoad != null) _cargoLoad.Dispose();
				_cargoLoad = load = CargoHoist.Lower(transform, _cargoCase);
				while (load != null && load.Moving)
				{
					await UniTask.Yield(cancellationToken: requestCancellationToken);
				}
				if (requestGeneration != _requestGeneration) return;
				requestCancellationToken.ThrowIfCancellationRequested();
			}
			if (allowLocalServicePoint)
			{
				requestLandingPoint = CreateLandingPoint(
					requestSupportType,
					timingSnapshot,
					requestCancellationToken);
				_landingPoint = requestLandingPoint;
				requestCargoTransferPoint =
					requestLandingPoint.GetComponent<HeliCargoTransferPoint>();
				requestHoist =
					requestLandingPoint.GetComponent<HoistExtractionPoint>();
				if (requestHoist != null) requestHoist.BindRequest(_supportRequestId);
			}

			bool cargoTransferred;
			if (requestSupportType == ESupportType.PriorityExfil &&
			    !allowLocalServicePoint)
			{
				cargoTransferred =
					await WaitForAuthoritativeCargoDeparture(
						requestCancellationToken);
			}
			else
			{
				int configWaitTime = timingSnapshot.WaitTimeSeconds;
				float waitTime = configWaitTime * 0.75f;

				cargoTransferred =
					await WaitForAvailableHelicopterWindow(
						waitTime,
						requestCargoTransferPoint,
						requestHoist,
						requestCancellationToken);
				if (requestGeneration != _requestGeneration)
				{
					return;
				}

				if (!cargoTransferred)
				{
					FireSupportAudio.Instance.PlayVoiceover(
						EVoiceoverType.SupportHeliHurry);

					cargoTransferred =
						await WaitForAvailableHelicopterWindow(
							configWaitTime - waitTime,
							requestCargoTransferPoint,
							requestHoist,
							requestCancellationToken);
				}
			}

			if (requestGeneration != _requestGeneration)
			{
				return;
			}

			if (requestSupportType == ESupportType.PriorityExfil &&
			    allowLocalServicePoint)
			{
				PublishLocalCargoDeparture(
					requestCargoTransferPoint,
					cargoTransferred);
			}

			if (load != null && load.Landed)
			{
				// The departure packet is also the remote visual's cue to close the
				// lid. The actual flight starts after the load is back at the door.
				requestCargoTransferPoint?.Seal();
				load.Raise(cargoTransferred);
				while (load != null && load.Moving)
				{
					await UniTask.Yield(cancellationToken: requestCancellationToken);
				}
				if (requestGeneration != _requestGeneration) return;
				requestCancellationToken.ThrowIfCancellationRequested();
			}
			helicopterAnimator.SetTrigger(s_flyAway);
			FireSupportAudio.Instance.PlayVoiceover(
				cargoTransferred
					? EVoiceoverType.SupportHeliLeavingAfterPickup
					: EVoiceoverType.SupportHeliLeavingNoPickup);
		}
		catch (OperationCanceledException)
		{
			ReturnToPoolSafely(requestGeneration);
		}
		finally
		{
			DestroyLandingPoint(requestLandingPoint);
		}
	}

	private async UniTask<bool> WaitForAvailableHelicopterWindow(
		float durationSeconds,
		HeliCargoTransferPoint cargoTransferPoint,
		HoistExtractionPoint hoist,
		CancellationToken cancellationToken)
	{
		float elapsedSeconds = 0f;
		while (elapsedSeconds < durationSeconds)
		{
			await UniTask.Yield(cancellationToken: cancellationToken);
			if (TryBeginImmediateCargoDeparture(cargoTransferPoint))
			{
				return true;
			}

			// A Fika host can offer a follow-up pickup before the first rider boards.
			if (_hoistObserver != null)
			{
				_hoistObserver.Tick(Time.deltaTime);
				if (_hoistObserver.Complete)
				{
					_hoistObserver.Dispose();
					_hoistObserver = null;
					var team = _teamHoist;
					try
					{
						while (team != null && team.Tick())
							await UniTask.Yield(cancellationToken: cancellationToken);
					}
					finally { team?.Dispose(); }
					return true;
				}
				if (_hoistObserver.Holds) continue;
			}
			if (hoist != null && hoist.HoldsDeparture)
			{
				continue;
			}

			if (hoist != null && hoist.HasPickedUp)
			{
				return true;
			}

			if (cargoTransferPoint != null && cargoTransferPoint.IsItemTransferOpen)
				FireSupportItemTransfer.CheckDedicatedWindow(cargoTransferPoint);
			if (cargoTransferPoint == null ||
			    (!cargoTransferPoint.IsItemTransferOpen &&
			     !cargoTransferPoint.IsSuccessfulTransferPending))
			{
				elapsedSeconds += Time.deltaTime;
			}
		}

		return TryBeginImmediateCargoDeparture(cargoTransferPoint);
	}

	private async UniTask<bool> WaitForAuthoritativeCargoDeparture(
		CancellationToken cancellationToken)
	{
		float elapsedSeconds = 0f;
		while (!_cargoDepartureRequested &&
		       elapsedSeconds < RemoteCargoDepartureFallbackSeconds)
		{
			await UniTask.Yield(cancellationToken: cancellationToken);
			elapsedSeconds += Time.deltaTime;
		}

		return _cargoDepartureRequested && _cargoTransferSucceeded;
	}

	private bool TryBeginImmediateCargoDeparture(
		HeliCargoTransferPoint cargoTransferPoint)
	{
		if (_requestSupportType != ESupportType.PriorityExfil)
		{
			return false;
		}

		if (!_cargoDepartureRequested &&
		    cargoTransferPoint?.HasCompletedTransfer == true)
		{
			_cargoDepartureRequested = true;
			_cargoTransferSucceeded = true;
			PublishLocalCargoDeparture(
				cargoTransferPoint,
				successfulTransfer: true);
		}

		return _cargoDepartureRequested;
	}

	private void PublishLocalCargoDeparture(
		HeliCargoTransferPoint cargoTransferPoint,
		bool successfulTransfer)
	{
		if (_cargoDeparturePublished)
		{
			return;
		}

		string requesterProfileId =
			cargoTransferPoint?.CompletedRequesterProfileId;
		if (string.IsNullOrWhiteSpace(requesterProfileId))
		{
			requesterProfileId =
				_gameWorld?.MainPlayer?.ProfileId?.Trim() ??
				string.Empty;
		}

		if (string.IsNullOrWhiteSpace(_supportRequestId) ||
		    string.IsNullOrWhiteSpace(requesterProfileId))
		{
			return;
		}

		if (string.IsNullOrWhiteSpace(
			    _pendingCargoDepartureRequesterProfileId))
		{
			_pendingCargoDepartureRequesterProfileId =
				requesterProfileId;
			_pendingCargoDepartureSuccessfulTransfer =
				successfulTransfer;
		}

		if (_cargoDeparturePublishAttempts == 0 ||
		    Time.unscaledTime >= _nextCargoDeparturePublishTime)
		{
			TryPublishPendingCargoDeparture();
		}
	}

	private void RetryPendingCargoDeparturePublication()
	{
		if (_cargoDeparturePublished ||
		    _cargoDeparturePublishAttempts <= 0 ||
		    _cargoDeparturePublishAttempts >=
		    CargoDeparturePublishMaxAttempts ||
		    string.IsNullOrWhiteSpace(
			    _pendingCargoDepartureRequesterProfileId) ||
		    Time.unscaledTime < _nextCargoDeparturePublishTime)
		{
			return;
		}

		TryPublishPendingCargoDeparture();
	}

	private void TryPublishPendingCargoDeparture()
	{
		if (_cargoDeparturePublished ||
		    _cargoDeparturePublishAttempts >=
		    CargoDeparturePublishMaxAttempts)
		{
			return;
		}

		_cargoDeparturePublishAttempts++;
		_cargoDeparturePublished =
			Uh60CargoDepartureNetworking.TryPublishDeparture(
				_supportRequestId,
				_pendingCargoDepartureRequesterProfileId,
				_pendingCargoDepartureSuccessfulTransfer);
		if (_cargoDeparturePublished)
		{
			return;
		}

		_nextCargoDeparturePublishTime =
			Time.unscaledTime +
			CargoDeparturePublishRetrySeconds;
		if (_cargoDeparturePublishAttempts >=
		    CargoDeparturePublishMaxAttempts)
		{
			FireSupportPlugin.LogSource?.LogWarning(
				$"TSC UH-60 cargo departure broadcast was not queued after {CargoDeparturePublishMaxAttempts} attempts; remote visuals will use their safety fallback.");
		}
	}

	private void OnRemoteCargoDepartureReceived(
		string supportRequestId,
		bool successfulTransfer)
	{
		if (_requestSupportType != ESupportType.PriorityExfil ||
		    string.IsNullOrWhiteSpace(_supportRequestId) ||
		    !string.Equals(
			    _supportRequestId,
			    supportRequestId,
			    StringComparison.Ordinal))
		{
			return;
		}

		_cargoDepartureRequested = true;
		_cargoTransferSucceeded = successfulTransfer;
	}

	[UsedImplicitly]
	private void OnHelicopterLeft()
	{
		ReturnToPoolSafely();
	}

	protected override void OnDisable()
	{
		EndActiveFlight();
		DestroyLandingPoint();
		base.OnDisable();
	}

	private void OnDestroy()
	{
		Uh60CargoDepartureNetworking.RemoteDepartureReceived -=
			OnRemoteCargoDepartureReceived;
		EndActiveFlight();
		DestroyLandingPoint();
		_rotorWash?.Dispose();
		_rotorWash = null;
	}

	private GameObject CreateLandingPoint(
		ESupportType requestSupportType,
		HelicopterTimingSnapshot timingSnapshot,
		CancellationToken cancellationToken)
	{
		if (requestSupportType == ESupportType.PriorityExfil)
		{
			return CreateCargoTransferPoint(cancellationToken);
		}

		return CreateExtractionPoint(
			timingSnapshot,
			cancellationToken);
	}

	private GameObject CreateCargoTransferPoint(
		CancellationToken cancellationToken)
	{
		GameObject cargoPoint =
			CreateLandingPointObject("HeliCargoTransferPoint");
		if (_cargoLoad != null && _cargoLoad.Landed)
		{
			cargoPoint.transform.SetPositionAndRotation(_cargoLoad.Floor + Vector3.up * .95f, Quaternion.identity);
			cargoPoint.GetComponent<BoxCollider>().size = new Vector3(2.9f, 2.4f, 2.9f);
		}
		HeliCargoTransferPoint transferPoint =
			cargoPoint.AddComponent<HeliCargoTransferPoint>();
		transferPoint.DispatchId = _supportRequestId;
		transferPoint.Initialize(cancellationToken);
		return cargoPoint;
	}

	private GameObject CreateExtractionPoint(
		HelicopterTimingSnapshot timingSnapshot,
		CancellationToken cancellationToken)
	{
		GameObject extractionPoint =
			CreateLandingPointObject("HeliExfilPoint");
		HeliExfiltrationPoint exfiltrationPoint =
			extractionPoint.AddComponent<HeliExfiltrationPoint>();
		exfiltrationPoint.Initialize(
			timingSnapshot.ExtractTimeSeconds,
			cancellationToken);
		// With the hoist on, the crew lowers a cable to clip on to and the
		// ground zone stays off; without it (or when the cable cannot reach
		// the ground here) the ground zone works as before.
		HoistExtractionPoint.TryAttach(
			extractionPoint,
			transform,
			timingSnapshot.ExtractTimeSeconds,
			cancellationToken);
		TscHh60Visual.Hh60Controller.Arrive(this, extractionPoint, cancellationToken);
		return extractionPoint;
	}

	private GameObject CreateLandingPointObject(string pointName)
	{
		var landingPoint = new GameObject
		{
			name = pointName,
			layer = 13,
			transform =
			{
				position = transform.position,
				eulerAngles = new Vector3(-90, 0, 0),
			}
		};
		var landingCollider = landingPoint.AddComponent<BoxCollider>();
		landingCollider.size = new Vector3(16.5f, 20f, 15);
		landingCollider.isTrigger = true;
		return landingPoint;
	}

	private void ReturnToPoolSafely(int expectedRequestGeneration = -1)
	{
		if (expectedRequestGeneration >= 0 &&
		    expectedRequestGeneration != _requestGeneration)
		{
			return;
		}

		if (_returningToPool)
		{
			return;
		}

		_returningToPool = true;
		_requestGeneration++;
		EndActiveFlight();
		DestroyLandingPoint();
		_cancellationToken = CancellationToken.None;
		_requestSupportType = ESupportType.Extract;
		_timingSnapshot = default;
		_hasTimingSnapshot = false;
		_allowLocalServicePoint = true;
		_supportRequestId = string.Empty;
		_cargoDepartureRequested = false;
		_cargoDeparturePublished = false;
		_cargoTransferSucceeded = false;
		_cargoDeparturePublishAttempts = 0;
		_nextCargoDeparturePublishTime = 0f;
		_pendingCargoDepartureRequesterProfileId = string.Empty;
		_pendingCargoDepartureSuccessfulTransfer = false;
		_rotorWash?.Reset();
		ReturnToPool();
	}

	private void DestroyLandingPoint()
	{
		DestroyLandingPoint(_landingPoint);
	}

	private void DestroyLandingPoint(GameObject landingPoint)
	{
		if (landingPoint == null)
		{
			return;
		}

		TscHh60Visual.Hh60Controller.Depart(landingPoint);
		Destroy(landingPoint);
		if (_landingPoint == landingPoint)
		{
			_landingPoint = null;
		}
	}

	private void EndActiveFlight()
	{
		TscHh60Visual.Hh60Controller.Cancel(this);
		_hoistObserver?.Dispose();
		_hoistObserver = null;
		_teamHoist?.Dispose();
		_teamHoist = null;
		if (_cargoLoad != null) _cargoLoad.Dispose();
		_cargoLoad = null;
		_cargoCase = null;
		_requestCts?.Cancel();
		_requestCts?.Dispose();
		_requestCts = null;
	}
}
