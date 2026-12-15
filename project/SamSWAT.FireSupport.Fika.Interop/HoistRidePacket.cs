using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Unity;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public sealed class HoistRidePacket : INetSerializable
{
	public HoistRideCue Cue;

	public void Serialize(NetDataWriter writer)
	{
		writer.Put(Cue.RequestId ?? string.Empty);
		writer.Put(Cue.ProfileId ?? string.Empty);
		writer.Put((int)Cue.Phase);
		writer.Put(Cue.Value);
		writer.Put(Cue.Cabin);
	}

	public void Deserialize(NetDataReader reader)
	{
		Cue = new HoistRideCue(reader.GetString(), reader.GetString(),
			(HoistPhase)reader.GetInt(), reader.GetFloat(), reader.GetBool());
	}
}
