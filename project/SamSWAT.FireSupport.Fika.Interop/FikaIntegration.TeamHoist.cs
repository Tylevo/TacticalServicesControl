using Comfort.Common;
using Cysharp.Threading.Tasks;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public static partial class FikaIntegration
{
	private static void TrackFirstRide(AuthorityRequestEntry entry, HoistRideCue cue)
	{
		// Take the roster while the caller is still in HumanPlayers. An extracted
		// client can disappear from it before their Aboard packet is processed.
		if (cue.Phase == HoistPhase.Lowering)
		{
			var players = GetServer()?.CoopHandler?.HumanPlayers;
			if (players == null || players.Count < 2) return;
			var caller = players.Find(p => p != null && p.ProfileId == cue.ProfileId);
			if (caller == null || string.IsNullOrWhiteSpace(caller.GroupId)) return;
			var teammates = new List<string>();
			foreach (var p in players)
			{
				if (p == null || p.IsAI || p.ProfileId == cue.ProfileId || p.GroupId != caller.GroupId ||
				    string.IsNullOrWhiteSpace(p.ProfileId) || p.HealthController?.IsAlive != true) continue;
				teammates.Add(p.ProfileId);
			}
			if (teammates.Count != 0)
			{
				lock (s_networkRequestGate)
					entry.Team = new TeamHoistQueue(cue, entry.Request.HelicopterWaitTimeSeconds, teammates);
			}
			return;
		}
		if (cue.Phase != HoistPhase.Aboard || entry.Team == null) return;
		// The raid owns this loop. The caller's helicopter and their local
		// interaction are both allowed to be disposed as soon as they extract.
		if (PollTeam(entry)) WatchTeam(entry, GetRaidCancellationToken()).Forget();
	}

	private static async UniTask WatchTeam(AuthorityRequestEntry entry, CancellationToken token)
	{
		try
		{
			do { await UniTask.Delay(250, cancellationToken: token); }
			while (PollTeam(entry));
		}
		catch (OperationCanceledException) { }
		catch (Exception ex) { s_logSource?.LogWarning($"TSC team pickup stopped: {ex.Message}"); }
	}

	private static bool PollTeam(AuthorityRequestEntry entry)
	{
		TeamHoistMessage? output;
		lock (s_networkRequestGate)
		{
			if (!s_authorityRequests.TryGetValue(entry.Request.SupportRequestId, out var current) ||
			    !ReferenceEquals(entry, current) || entry.Team.Finished) return false;
			entry.Team.Prune(IsActiveHuman);
			output = entry.Team.Poll(Time.time);
		}
		if (output.HasValue) BroadcastTeam(output.Value);
		return !entry.Team.Finished;
	}

	private static FikaPlayer FindActiveHuman(string id)
	{
		var handler = GetServer()?.CoopHandler;
		if (handler?.HumanPlayers == null) return null;
		foreach (var player in handler.HumanPlayers)
		{
			if (player != null && !player.IsAI && player.ProfileId == id &&
			    player.HealthController?.IsAlive == true && handler.ExtractedPlayers?.Contains(player.NetId) != true)
				return player;
		}
		return null;
	}

	private static bool IsActiveHuman(string id) => FindActiveHuman(id) != null;

	private static void OnLocalTeamHoist(TeamHoistMessage message)
	{
		try
		{
			if (FikaBackendUtils.IsServer && !IsFikaHeadlessHost()) HandleTeam(message, GetLocalProfileId());
			else if (FikaBackendUtils.IsClient)
			{
				var client = s_client ?? Singleton<FikaClient>.Instance;
				var packet = new TeamHoistPacket { Message = message };
				if (client != null) client.SendData(ref packet, DeliveryMethod.ReliableOrdered);
			}
		}
		catch (Exception ex) { s_logSource?.LogWarning($"TSC team hoist message failed: {ex.Message}"); }
	}

	private static void OnServerTeamHoist(TeamHoistPacket packet, NetPeer peer)
	{
		if (packet != null && peer?.Player != null) HandleTeam(packet.Message, peer.Player.ProfileId);
	}

	private static void HandleTeam(TeamHoistMessage input, string sender)
	{
		if (!input.Valid || sender != input.Cue.ProfileId) return;
		TeamHoistMessage? output;
		lock (s_networkRequestGate)
		{
			if (!s_authorityRequests.TryGetValue(input.Cue.RequestId, out var entry) ||
			    entry.LastHoistPhase != HoistPhase.Aboard || entry.Team == null) return;
			if (input.Action == TeamHoistAction.Claim)
			{
				// The actual hook reach is checked locally both before and after
				// the grant. Allow for the offset pulley and replicated movement.
				var player = FindActiveHuman(sender);
				if (player == null || (player.Position - entry.Request.Position).sqrMagnitude > 100f) return;
			}
			output = entry.Team.Accept(input, sender, Time.time);
		}
		if (output.HasValue) BroadcastTeam(output.Value);
	}

	private static void BroadcastTeam(TeamHoistMessage output)
	{
		if (!IsFikaHeadlessHost()) TeamHoistSync.Receive(output);
		var server = GetServer();
		var packet = new TeamHoistPacket { Message = output };
		if (server != null) server.SendData(ref packet, DeliveryMethod.ReliableOrdered, broadcast: true);
	}

	private static void OnClientTeamHoist(TeamHoistPacket packet)
	{
		if (packet == null || !packet.Message.Valid) return;
		var message = packet.Message;
		var original = new HoistRideCue(message.Cue.RequestId, message.Caller, HoistPhase.Aboard, 0f, false);
		lock (s_networkRequestGate)
		{
			if (!s_acceptedClientEvents.TryGetValue(original.RequestId, out var accepted) ||
			    !accepted.MatchesHoist(original)) return;
		}
		TeamHoistSync.Receive(message);
	}
}
