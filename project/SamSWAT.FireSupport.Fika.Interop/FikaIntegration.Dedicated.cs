using Comfort.Common;
using Cysharp.Threading.Tasks;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Fika.Core.Main.Utils;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public enum DedicatedAction : byte { Features, Reserve, Grant, Reject, Release, Guest, HideKit, RestoreKit, ConsumeKit }

public sealed class DedicatedControlPacket : INetSerializable
{
	public const int Revision = -21001;
	public DedicatedAction Op;
	public int Id, Stream;
	public string Value = "", Permit = "";
	public void Serialize(NetDataWriter w)
	{
		w.Put((byte)Op);
		w.Put(Id);
		w.Put(Stream);
		w.Put(Value ?? "");
		if (Op == DedicatedAction.Reserve) w.Put(Permit ?? "");
	}
	public void Deserialize(NetDataReader r)
	{
		Op = (DedicatedAction)r.GetByte();
		Id = r.GetInt();
		Stream = r.GetInt();
		Value = r.GetString();
		Permit = Op == DedicatedAction.Reserve ? r.GetString() : "";
	}
}

public static partial class FikaIntegration
{
	// A real player still runs the normal paid sequence and local animation.
	// The dedicated process owns admission, scene routing and final confirmation.
	private sealed class Flight
	{
		public NetPeer Peer;
		public int NetId;
		public DedicatedPickup Pickup;
		public string Kit;
		public float Closing;
		public bool Spent;
	}
	private static readonly HashSet<NetPeer> s_dedicatedPeers = new();
	private static bool DedicatedCargoEnabled => DedicatedCargo.PatchesReady &&
		FireSupportServiceAvailability.IsServiceEnabledForAuthority(ESupportType.PriorityExfil);

	private static void OnDedicatedCargoDeparture(Uh60CargoDeparturePacket p, NetPeer peer)
	{
		if (!DedicatedHost || p == null || p.SupportType != ESupportType.PriorityExfil ||
		    string.IsNullOrEmpty(p.SupportRequestId) || p.SupportRequestId.Length > 96 ||
		    peer?.Player == null || peer.Player.ProfileId != p.RequesterProfileId) return;
		lock (s_networkRequestGate)
		{
			if (!s_authorityRequests.TryGetValue(p.SupportRequestId, out var entry) ||
			    entry.OriginPeer != peer || entry.Request.SupportType != ESupportType.PriorityExfil ||
			    entry.Request.RequesterProfileId != p.RequesterProfileId ||
			    !entry.TryGetOutcome(out var result) || !result.Result.Accepted ||
			    !DedicatedCargo.Close(p.SupportRequestId, p.RequesterProfileId)) return;
		}
		// This is a departure cue only. Native inventory movement and mail stay
		// authoritative and never depend on a client's success notification.
		OnLocalUh60CargoDeparture(p.SupportRequestId, p.RequesterProfileId, p.SuccessfulTransfer);
	}

	private static Flight s_flight;
	private static int s_stream, s_nonce, s_epoch;
	private static TaskCompletionSource<int> s_reservation;
	private static string s_hiddenKit;
	private static int s_hiddenStream;
	private static bool DedicatedHost => FikaBackendUtils.IsServer && FikaBackendUtils.IsHeadless;

	private static void ResetDedicated()
	{
		s_epoch++;
		if (s_hiddenKit != null)
			ApplyKit(new DedicatedControlPacket { Op = DedicatedAction.RestoreKit, Stream = s_hiddenStream, Value = s_hiddenKit });
		s_dedicatedPeers.Clear();
		s_flight = null;
		s_reservation?.TrySetResult(0);
		s_reservation = null;
		s_hiddenKit = null;
		s_hiddenStream = 0;
		DedicatedServices.Reset();
		EscortBridge.Roster.Reset();
		DedicatedCargo.Reset();
	}

	private static void OnDedicatedReply(DedicatedControlPacket p)
	{
		if (p == null || s_client == null || !FikaBackendUtils.IsClient) return;
		if (p.Op == DedicatedAction.Features && p.Id == DedicatedControlPacket.Revision)
		{
			var oldPrice = DedicatedServices.EscortCost;
			var oldCurrency = DedicatedServices.EscortCurrency;
			DedicatedServices.ApplyCoveredPickup(p.Stream, p.Value);
			if (oldPrice != DedicatedServices.EscortCost || oldCurrency != DedicatedServices.EscortCurrency)
				FireSupportPayment.NotifySettingsChanged("Dedicated covered pickup");
			DedicatedServices.Cargo = (p.Stream & 2) != 0 && DedicatedCargo.PatchesReady;
			if ((p.Stream & 1) != 0)
			{
				DedicatedServices.Reserve = ReserveFlight;
				DedicatedServices.Release = ReleaseFlight;
				FultonSceneSync.EnableClientRelay(PublishDedicatedFrame);
			}
			s_logSource?.LogInfo($"TSC dedicated services ready. Fulton={DedicatedServices.CanOrder}, Cargo={DedicatedServices.Cargo}, Covered pickup={DedicatedServices.CoveredPickup}.");
			return;
		}
		if (p.Op == DedicatedAction.Grant || p.Op == DedicatedAction.Reject)
		{
			if (p.Id == s_nonce && s_reservation != null)
				s_reservation.TrySetResult(p.Op == DedicatedAction.Grant ? p.Stream : 0);
			else if (p.Op == DedicatedAction.Grant && p.Stream > 0 && p.Stream != DedicatedServices.Stream)
				SendRelease(p.Stream);
			return;
		}
		if (p.Op == DedicatedAction.Guest && DedicatedServices.IsCaller && p.Stream == DedicatedServices.Stream &&
		    p.Id >= 0 && p.Id <= (int)FultonAsk.RetryClip)
		{
			FultonRequests.Receive(new FultonRequest { Stream = p.Stream, Action = (FultonAsk)p.Id, Player = p.Value });
			return;
		}
		if (p.Op == DedicatedAction.HideKit || p.Op == DedicatedAction.RestoreKit || p.Op == DedicatedAction.ConsumeKit)
			ApplyKit(p);
	}

	private static async Task<int> ReserveFlight(string kit, CancellationToken token)
	{
		var client = s_client;
		if (client == null || s_reservation != null || DedicatedServices.IsCaller || token.IsCancellationRequested) return 0;
		var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		s_reservation = pending;
		try
		{
			var packet = new DedicatedControlPacket { Op = DedicatedAction.Reserve, Id = ++s_nonce,
				Permit = FireSupportProgression.Permit, Value = kit };
			client.SendData(ref packet, DeliveryMethod.ReliableOrdered);
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, GetRaidCancellationToken());
			timeout.CancelAfter(10000);
			using var registration = timeout.Token.Register(() => pending.TrySetResult(0));
			int stream = await pending.Task;
			await UniTask.SwitchToMainThread();
			if (stream <= 0 || client != s_client || pending != s_reservation) return 0;
			DedicatedServices.Stream = stream;
			return stream;
		}
		finally
		{
			if (pending == s_reservation) s_reservation = null;
		}
	}

	private static void SendRelease(int stream)
	{
		var packet = new DedicatedControlPacket { Op = DedicatedAction.Release, Stream = stream };
		s_client?.SendData(ref packet, DeliveryMethod.ReliableOrdered);
	}

	private static void ReleaseFlight(int stream)
	{
		if (stream <= 0 || stream != DedicatedServices.Stream) return;
		DedicatedServices.Stream = 0;
		SendRelease(stream);
	}

	private static void PublishDedicatedFrame(FultonSceneFrame frame, bool reliable)
	{
		if (s_client == null || !DedicatedServices.IsCaller || frame.Stream != DedicatedServices.Stream ||
		    frame.Owner != GetLocalProfileId() || frame.Has(FultonView.End)) return;
		var packet = new FultonScenePacket { Frame = frame };
		s_client.SendData(ref packet, reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable);
	}

	private static void OnDedicatedControl(DedicatedControlPacket p, NetPeer peer)
	{
		if (!DedicatedHost || p == null || s_server == null || peer == null) return;
		if (p.Op == DedicatedAction.Release && s_flight?.Peer == peer && s_flight.Pickup.Stream == p.Stream)
		{
			// Fika's player-extracted packet may arrive just after the last pose.
			if (s_flight.Pickup.Last?.Team?.Towing == true) s_flight.Closing = Time.unscaledTime + 3f;
			else CloseFlight(false);
		}
		else if (p.Op == DedicatedAction.Reserve && peer.Player != null && p.Id > 0 &&
		         p.Value != null && p.Value.Length <= 64 && p.Permit?.Length <= 512)
			ApproveFlight(p.Id, p.Value, p.Permit, peer, s_epoch).Forget();
	}

	private static async UniTaskVoid ApproveFlight(int nonce, string kit, string permit, NetPeer peer, int epoch)
	{
		var server = s_server;
		string id = peer.Player.ProfileId;
		var reply = new DedicatedControlPacket { Op = DedicatedAction.Reject, Id = nonce };
		try
		{
			if (!s_dedicatedPeers.Contains(peer) || s_flight != null || FindActiveHuman(id) == null || !FultonBridge.IsReady) return;
			var permission = await FireSupportServerConfigClient.VerifyProgressionPermitAsync(
				permit, id, GetRaidCancellationToken());
			await UniTask.SwitchToMainThread();
			if (!permission.Ok || epoch != s_epoch || server != s_server || !DedicatedHost ||
			    peer.Player?.ProfileId != id || s_flight != null || FindActiveHuman(id) == null ||
			    !FireSupportServiceAvailability.IsServiceEnabledForAuthority(ESupportType.Fulton)) return;
			if (kit.Length > 0)
			{
				var loose = FindKitLoot(kit);
				if (loose == null || !loose.gameObject.activeSelf ||
				    (loose.transform.position - peer.Player.Position).sqrMagnitude > 25f) return;
			}
			s_flight = new Flight { Peer = peer, NetId = peer.Player.NetId, Kit = kit,
				Pickup = new DedicatedPickup(id, ++s_stream, Time.unscaledTime) };
			if (kit.Length > 0) SyncKit(s_flight, DedicatedAction.HideKit);
			reply.Op = DedicatedAction.Grant;
			reply.Stream = s_stream;
			s_logSource?.LogInfo($"TSC dedicated Fulton reserved stream {s_stream}, carried kit={kit.Length > 0}.");
		}
		catch (OperationCanceledException) { }
		catch (Exception ex) { s_logSource?.LogWarning($"TSC dedicated pickup refused: {ex.Message}"); }
		finally
		{
			if (epoch == s_epoch && server == s_server && peer.Player?.ProfileId == id)
				server.SendDataToPeer(ref reply, DeliveryMethod.ReliableOrdered, peer);
		}
	}

	private static void ForwardDedicatedInteraction(FultonRequestPacket packet, NetPeer peer)
	{
		var flight = s_flight;
		if (flight == null || flight.Peer == peer || flight.Closing > 0 || !s_dedicatedPeers.Contains(peer)) return;
		var player = FindActiveHuman(peer.Player.ProfileId);
		if (player == null || flight.Pickup.Last?.Team == null) return;
		var site = flight.Pickup.Last.Team.Site;
		bool near = (player.Position - new Vector3(site.X, site.Y, site.Z)).sqrMagnitude <= 36f;
		var request = new FultonRequest { Stream = packet.Stream, Player = player.ProfileId, Action = packet.Action };
		if (!flight.Pickup.Request(request, near)) return;
		var forward = new DedicatedControlPacket { Op = DedicatedAction.Guest, Stream = request.Stream,
			Id = (int)request.Action, Value = request.Player };
		s_server.SendDataToPeer(ref forward, DeliveryMethod.ReliableOrdered, flight.Peer);
	}

	private static void OnDedicatedScene(FultonScenePacket packet, NetPeer peer)
	{
		var flight = s_flight;
		if (flight == null || peer != flight.Peer || !DedicatedHost || peer?.Player == null) return;
		var frame = packet?.Frame;
		var previous = flight.Pickup.Last;
		if (!flight.Pickup.Accept(peer.Player.ProfileId, frame, Time.unscaledTime)) return;
		// Towing starts at the kit charge. The visual snatch comes later,
		// once the slack runs out, and may never play on a disconnect.
		if (frame.Team?.Towing == true && flight.Kit.Length > 0 && !flight.Spent)
		{
			flight.Spent = true;
			SyncKit(flight, DedicatedAction.ConsumeKit);
		}
		SendFultonScene(frame, frame.Changed(previous) || frame.Number % 20 == 0);
	}

	private static void PollDedicatedFlight()
	{
		var f = s_flight;
		bool confirmed = s_server?.CoopHandler?.ExtractedPlayers?.Contains(f.NetId) == true;
		if (confirmed && f.Pickup.Last?.Team?.Towing == true && f.Pickup.Last.Team.Tau >= f.Pickup.Last.Team.Duration - 1f)
			CloseFlight(true);
		else if (f.Pickup.Expired(Time.unscaledTime) || (f.Closing > 0 && Time.unscaledTime >= f.Closing))
			CloseFlight(false);
	}

	private static void CloseFlight(bool confirmed)
	{
		var f = s_flight;
		s_flight = null;
		var final = f.Pickup.Complete(confirmed) ?? f.Pickup.End();
		if (final != null && s_server != null) SendFultonScene(final, true);
		if (f.Kit.Length > 0 && !f.Spent) SyncKit(f, DedicatedAction.RestoreKit);
		s_logSource?.LogInfo($"TSC dedicated Fulton closed stream {f.Pickup.Stream}, confirmed={confirmed}.");
	}

	private static LootItem FindKitLoot(string id)
	{
		var world = Singleton<GameWorld>.Instance;
		if (world?.LootList == null || string.IsNullOrWhiteSpace(id)) return null;
		foreach (var item in world.LootList)
			if (item is LootItem loot && loot.Item?.Id == id && loot.Item.TemplateId.ToString() == "66f51f3a0000000000000a10" &&
			    loot.Item.CurrentAddress is OwnerItself own && ReferenceEquals(own._owner, loot.ItemOwner)) return loot;
		return null;
	}

	private static void SyncKit(Flight f, DedicatedAction op)
	{
		var packet = new DedicatedControlPacket { Op = op, Stream = f.Pickup.Stream, Value = f.Kit };
		ApplyKit(packet);
		// The owner already hides, consumes or restores the real item in KitUse.
		foreach (var peer in s_dedicatedPeers)
			if (peer != f.Peer) s_server.SendDataToPeer(ref packet, DeliveryMethod.ReliableOrdered, peer);
	}

	private static void ApplyKit(DedicatedControlPacket packet)
	{
		if (packet.Op == DedicatedAction.HideKit)
		{
			s_hiddenKit = packet.Value;
			s_hiddenStream = packet.Stream;
			FindKitLoot(packet.Value)?.gameObject.SetActive(false);
			return;
		}
		if (s_hiddenKit != packet.Value || s_hiddenStream != packet.Stream) return;
		s_hiddenKit = null;
		var loot = FindKitLoot(packet.Value);
		if (loot == null) return;
		if (packet.Op == DedicatedAction.ConsumeKit) Singleton<GameWorld>.Instance.DestroyLoot(loot);
		else loot.gameObject.SetActive(true);
	}
}
