using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Integration;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

// The caller is identified by Fika's peer. The guest sends no identity,
// destination, payment, equipment data or extraction result.
public sealed class FultonRequestPacket : INetSerializable
{
	public int Stream;
	public FultonAsk Action;
	public void Serialize(NetDataWriter w) { w.Put(Stream); w.Put((byte)Action); }
	public void Deserialize(NetDataReader r) { Stream = r.GetInt(); Action = (FultonAsk)r.GetByte(); }
}

public static partial class FikaIntegration
{
	private static void SendFultonRequest(FultonRequest r)
	{
		if (s_client == null || r == null || !r.Valid) return;
		var packet = new FultonRequestPacket { Stream = r.Stream, Action = r.Action };
		s_client.SendData(ref packet, DeliveryMethod.ReliableOrdered);
	}

	private static void OnFultonRequest(FultonRequestPacket packet, NetPeer peer)
	{
		if (packet == null || peer?.Player == null || s_server == null) return;
		if (DedicatedHost)
		{
			ForwardDedicatedInteraction(packet, peer);
			return;
		}
		if (IsFikaHeadlessHost()) return;
		FultonRequests.Receive(new FultonRequest
		{
			Stream = packet.Stream, Player = peer.Player.ProfileId, Action = packet.Action
		});
	}
}
