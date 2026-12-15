using System;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>A single accepted dispatch can cover one native cargo operation.</summary>
public sealed class DedicatedCargoTicket
{
	public const string Prefix = "TSC-CARGO/";
	private readonly string _profile;
	private readonly string _request;
	private readonly int _service;
	private readonly float _deadline;
	private ushort? _operation;
	private bool _departed;

	public DedicatedCargoTicket(string profile, string request, int service, float deadline)
	{
		_profile = profile;
		_request = request;
		_service = service;
		_deadline = deadline;
	}

	public bool Matches(string profile, string request, int service, float now) =>
		!_departed && now < _deadline && !string.IsNullOrWhiteSpace(profile) &&
		!string.IsNullOrWhiteSpace(request) && profile == _profile && request == _request && service == _service;

	public bool TryBind(string profile, string request, int service, ushort operation, float now)
	{
		if (!Matches(profile, request, service, now) || (_operation.HasValue && _operation.Value != operation))
			return false;
		_operation = operation;
		return true;
	}

	public bool Close(string profile, string request)
	{
		if (_departed || profile != _profile || request != _request) return false;
		_departed = true;
		return true;
	}
}
