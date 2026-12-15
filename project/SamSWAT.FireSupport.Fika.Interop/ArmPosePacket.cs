using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Integration;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public sealed class ArmPosePacket : INetSerializable
{
	public ArmPose Pose;
	public void Serialize(NetDataWriter writer) => writer.PutBytesWithLength(Pose.Encode());

	public void Deserialize(NetDataReader reader)
	{
		Pose = null;
		if (reader.AvailableBytes < sizeof(ushort)) return;
		int size = reader.GetUShort();
		if (size <= 0 || size > reader.AvailableBytes) return;
		if (size > ArmPose.MaxBytes)
		{
			reader.GetBytesSegment(size);
			return;
		}
		var bytes = new byte[size];
		reader.GetBytes(bytes, size);
		Pose = ArmPose.Decode(bytes);
	}
}

public static partial class FikaIntegration
{
	private static void SendArms(ArmPose pose)
	{
		var packet = new ArmPosePacket { Pose = pose };
		var delivery = pose.Transition ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable;
		if (s_server != null) s_server.SendData(ref packet, delivery, broadcast: true);
		else if (s_client != null) s_client.SendData(ref packet, delivery);
	}

	private static void OnServerArms(ArmPosePacket packet, NetPeer peer)
	{
		var pose = packet?.Pose;
		if (pose == null || peer?.Player == null || peer.Player.ProfileId != pose.Owner || s_server == null) return;
		if (!IsFikaHeadlessHost()) ArmPoseSync.Receive(pose);
		SendArms(pose);
	}

	private static void OnClientArms(ArmPosePacket packet) => ArmPoseSync.Receive(packet?.Pose);
}
