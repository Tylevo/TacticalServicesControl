using Comfort.Common;
using EFT;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public sealed class CoveredPickupRosterPacket : INetSerializable
{
	public const int MaxBots = 256;
	public string RequestId = "";
	public int Serial;
	public int[] Bots = Array.Empty<int>();

	public void Serialize(NetDataWriter w)
	{
		w.Put(RequestId);
		w.Put(Serial);
		w.Put((ushort)Bots.Length);
		foreach (var id in Bots) w.Put(id);
	}

	public void Deserialize(NetDataReader r)
	{
		RequestId = r.GetString(96);
		Serial = r.GetInt();
		int count = r.GetUShort();
		if (count > MaxBots) throw new FormatException("Invalid Covered pickup roster size.");
		Bots = count == 0 ? Array.Empty<int>() : new int[count];
		for (int i = 0; i < count; i++) Bots[i] = r.GetInt();
	}
}

public static partial class FikaIntegration
{
	private static void PollCoveredPickup()
	{
		var roster = EscortBridge.Roster;
		if (s_client == null || !roster.TryPoll(Time.unscaledTime, out int serial)) return;
		var query = new CoveredPickupRosterPacket { RequestId = roster.RequestId, Serial = serial };
		try { s_client.SendData(ref query, DeliveryMethod.Unreliable); }
		catch (Exception ex) { s_logSource?.LogWarning($"Covered pickup roster query failed: {ex.Message}"); }
	}

	private static void OnCoveredPickupQuery(CoveredPickupRosterPacket query, NetPeer peer)
	{
		if (!DedicatedHost || s_server == null || peer?.Player == null || !s_dedicatedPeers.Contains(peer) ||
		    query == null || query.Serial <= 0 || query.Bots.Length != 0 || string.IsNullOrEmpty(query.RequestId)) return;

		try
		{
			float now = Time.unscaledTime;
			string callerId = peer.Player.ProfileId;
			AuthorityRequestEntry entry;
			lock (s_networkRequestGate)
			{
				if (!s_authorityRequests.TryGetValue(query.RequestId, out entry) ||
				    entry.Request.SupportType != ESupportType.Escort || entry.Cover == null ||
				    !entry.Cover.TryReply(now, entry.OriginPeer == peer, entry.Request.RequesterProfileId == callerId,
					    entry.TryGetOutcome(out var outcome) && outcome.Result.Accepted,
					    entry.LastHoistPhase is HoistPhase.Aboard or HoistPhase.Retracting or HoistPhase.Closed)) return;
			}

			var caller = FindActiveHuman(callerId);
			var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
			if (caller == null || players == null || players.Count > CoveredPickupRosterPacket.MaxBots) return;
			var ids = new List<int>();
			foreach (var player in players)
				if (player is FikaPlayer bot && bot != null && bot.IsAI && EscortBridge.IsHostileBot(caller, bot))
					ids.Add(bot.NetId);

			var reply = new CoveredPickupRosterPacket {
				RequestId = query.RequestId, Serial = query.Serial, Bots = ids.ToArray()
			};
			s_server.SendDataToPeer(ref reply, DeliveryMethod.Unreliable, peer);
			if (entry.LastCoverCount != ids.Count)
			{
				entry.LastCoverCount = ids.Count;
				s_logSource?.LogInfo($"Covered pickup host confirmed {ids.Count} hostile bots for the caller.");
			}
		}
		catch (Exception ex) { s_logSource?.LogWarning($"Covered pickup roster unavailable: {ex.Message}"); }
	}

	private static void OnCoveredPickupReply(CoveredPickupRosterPacket reply)
	{
		var roster = EscortBridge.Roster;
		if (reply == null || !FikaBackendUtils.IsClient || !DedicatedServices.CoveredPickup ||
		    roster.RequestId.Length == 0 || reply.RequestId != roster.RequestId) return;

		var handler = s_client?.CoopHandler;
		if (handler?.Players == null || handler.HumanPlayers == null) return;
		var observed = new List<Player>(reply.Bots.Length);
		foreach (int id in reply.Bots)
		{
			if (!handler.Players.TryGetValue(id, out var player) || player == null ||
			    player is not ObservedPlayer || !player.IsObservedAI || player.NetId != id ||
			    player.IsYourPlayer || player.HealthController?.IsAlive != true ||
			    handler.HumanPlayers.Contains(player) || handler.ExtractedPlayers?.Contains(id) == true) continue;
			observed.Add(player);
		}
		int previous = roster.Count;
		if (roster.Apply(reply.RequestId, reply.Serial, Time.unscaledTime, observed) &&
		    (previous != roster.Count || reply.Serial == 1))
			s_logSource?.LogInfo($"Covered pickup matched {roster.Count} of {reply.Bots.Length} host-confirmed bots.");
	}
}
