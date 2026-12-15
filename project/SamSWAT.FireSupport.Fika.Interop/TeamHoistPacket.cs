using Fika.Core.Networking.LiteNetLib.Utils;
using SamSWAT.FireSupport.ArysReloaded.Unity;

namespace SamSWAT.FireSupport.ArysReloaded.Fika;

public sealed class TeamHoistPacket : INetSerializable
{
	public TeamHoistMessage Message;

	public void Serialize(NetDataWriter writer)
	{
		writer.Put((int)Message.Action);
		writer.Put(Message.Caller);
		writer.Put(Message.Turn);
		new HoistRidePacket { Cue = Message.Cue }.Serialize(writer);
		writer.Put(Message.Eligible.Length);
		foreach (string id in Message.Eligible) writer.Put(id);
	}

	public void Deserialize(NetDataReader reader)
	{
		Message = default;
		var action = (TeamHoistAction)reader.GetInt();
		string caller = reader.GetString();
		int turn = reader.GetInt();
		var ride = new HoistRidePacket();
		ride.Deserialize(reader);
		int count = reader.GetInt();
		if (count < 0 || count > TeamHoistMessage.MaxTeam || (count != 0 && action != TeamHoistAction.Offer)) return;
		var eligible = new string[count];
		for (int i = 0; i < count; i++) eligible[i] = reader.GetString();
		Message = new TeamHoistMessage(action, caller, turn, ride.Cue, eligible);
	}
}
