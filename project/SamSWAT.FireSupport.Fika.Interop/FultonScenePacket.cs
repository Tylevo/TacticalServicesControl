using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Integration;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

// A human host sends directly. A dedicated host validates the reserved
// caller and stream before forwarding a sample to the other clients.
public sealed class FultonScenePacket : INetSerializable
{
	public FultonSceneFrame Frame;
	internal byte SceneVersion;
	public void Serialize(NetDataWriter writer) => writer.PutBytesWithLength(Frame.Encode());

	public void Deserialize(NetDataReader reader)
	{
		Frame = null;
		SceneVersion = 0;
		if (reader.AvailableBytes < sizeof(ushort)) return;
		int size = reader.GetUShort();
		if (size <= 0 || size > reader.AvailableBytes) return;
		if (size > FultonSceneFrame.MaxBytes)
		{
			reader.GetBytesSegment(size);
			return;
		}
		var bytes = new byte[size];
		reader.GetBytes(bytes, size);
		SceneVersion = bytes[0];
		Frame = FultonSceneFrame.Decode(bytes);
	}
}

public static partial class FikaIntegration
{
	private static void SendFultonScene(FultonSceneFrame frame, bool reliable)
	{
		if (s_server == null || !frame.Valid) return;
		var packet = new FultonScenePacket { Frame = frame };
		s_server.SendData(ref packet, reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable, broadcast: true);
		if (frame.Number == 1 || frame.Has(FultonView.End))
			s_logSource?.LogInfo($"TSC Fulton host scene {frame.Stream}, sample {frame.Number}, {frame.Flags}, protocol {FultonSceneFrame.Version}.");
	}

	private static void OnClientFultonScene(FultonScenePacket packet)
	{
		if (packet?.Frame != null)
		{
			if (packet.Frame.Stream != DedicatedServices.Stream)
				FultonSceneSync.Receive(packet.Frame);
		}
		else if (packet != null) FultonSceneSync.ReportVersionMismatch(packet.SceneVersion);
	}
}
