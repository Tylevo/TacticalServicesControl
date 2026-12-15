using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using SamSWAT.FireSupport.ArysReloaded.Unity;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

public enum ArmActivity : byte { Idle, Buy, Deploy, Radar, Hoist, Fulton }

// Only the visible arm joints and tablet state. The remote client never receives
// a transform for a player's root, actions to perform or the contents of a menu.
public sealed class ArmPose
{
	public const int First = (int)FultonBone.LCollarbone;
	public const int Count = (int)FultonBone.RDigit53 - First + 1;
	public const int MaxBytes = 1140;
	// The root is a small displacement from Fika's player, never an absolute
	// destination. The other positions are in the parent bone's local space.
	public float Dress = -1;
	internal SlingCue Sling;
	public float HoistSeconds = -1f, HoistYaw;
	public Vector3 Origin;
	public Quaternion Facing = Quaternion.Identity;
	public bool Left;
	public Vector3[] Places = Array.Empty<Vector3>();
	public bool Full => Activity is ArmActivity.Fulton or ArmActivity.Hoist;
	public int Length => Full ? FultonSkeleton.Count : Activity == ArmActivity.Idle ? 0 : Count;
	public string Owner = string.Empty;
	public int Number;
	public ArmActivity Activity;
	public bool Worn, Transition;
	public Quaternion[] Joints = Array.Empty<Quaternion>();
	public bool Screen => Activity is ArmActivity.Buy or ArmActivity.Deploy or ArmActivity.Radar;

	public bool Valid
	{
		get
		{
			if (string.IsNullOrWhiteSpace(Owner) || Owner.Length > 64 || Number <= 0 ||
			    Activity > ArmActivity.Fulton || (Screen && !Worn) ||
			    Joints == null || Joints.Length != Length || Places == null || Places.Length != (Full ? Length : 0)) return false;
			if (Sling.Id != 0 && (!Sling.Valid || Screen)) return false;
			for (int i = 0; i < Places.Length; i++)
				if (!(Places[i].LengthSquared() <= (i == 0 ? 9f : 1f))) return false;
			if (!(Dress >= -1 && Dress <= 869) || (Dress >= 0 && (Activity != ArmActivity.Fulton ||
			    !(Origin.LengthSquared() < 16) || !(Math.Abs(Facing.LengthSquared() - 1f) < .02f)))) return false;
			if (HoistSeconds != -1f && (Activity != ArmActivity.Hoist ||
			    !(HoistSeconds >= 0f && HoistSeconds <= HoistDeliveryClip.Seconds && Math.Abs(HoistYaw) <= 360f))) return false;
			foreach (var q in Joints)
				if (!(Math.Abs(q.LengthSquared() - 1f) < .02f)) return false;
			return true;
		}
	}

	public byte[] Encode()
	{
		using var stream = new MemoryStream(MaxBytes);
		using var w = new BinaryWriter(stream);
		// Preserve v2/v3 for all frames outside a stow. The cue rides in
		// successive samples so a coalesced first packet cannot lose it.
		w.Write((byte)(Sling.Active ? 4 : HoistSeconds >= 0f ? 3 : 2));
		w.Write(Owner);
		w.Write(Number);
		w.Write((byte)Activity);
		w.Write(Worn);
		w.Write(Transition);
		void Put(float f) => w.Write((short)Math.Round(Math.Clamp(f, -1f, 1f) * 32767f));
		foreach (var q in Joints) { Put(q.X); Put(q.Y); Put(q.Z); Put(q.W); }
		void Millimetres(float f) => w.Write((short)Math.Round(f * 1000f));
		foreach (var v in Places) { Millimetres(v.X); Millimetres(v.Y); Millimetres(v.Z); }
		if (Activity == ArmActivity.Fulton)
		{
			w.Write(Dress);
			if (Dress >= 0)
			{
				w.Write(Origin.X); w.Write(Origin.Y); w.Write(Origin.Z);
				w.Write(Facing.X); w.Write(Facing.Y); w.Write(Facing.Z); w.Write(Facing.W);
				w.Write(Left);
			}
		}
		if (Sling.Active)
		{
			w.Write(Sling.Id);
			w.Write(Sling.Slot);
			w.Write(Sling.Quick);
			w.Write(Sling.Seconds);
			w.Write(HoistSeconds >= 0f);
		}
		if (HoistSeconds >= 0f) { w.Write(HoistSeconds); w.Write(HoistYaw); }
		return stream.ToArray();
	}

	public static ArmPose Decode(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes || bytes[0] is not (2 or 3 or 4)) return null;
		try
		{
			using var stream = new MemoryStream(bytes, writable: false);
			using var r = new BinaryReader(stream);
			stream.Position = 1;
			var p = new ArmPose
			{
				Owner = r.ReadString(), Number = r.ReadInt32(), Activity = (ArmActivity)r.ReadByte(),
				Worn = r.ReadBoolean(), Transition = r.ReadBoolean()
			};
			int n = p.Length;
			if (stream.Length - stream.Position < n * (p.Full ? 14 : 8)) return null;
			p.Joints = new Quaternion[n];
			float Component() => r.ReadInt16() / 32767f;
			for (int i = 0; i < n; i++)
				p.Joints[i] = new Quaternion(Component(), Component(), Component(), Component());
			if (p.Full)
			{
				p.Places = new Vector3[n];
				float Metres() => r.ReadInt16() / 1000f;
				for (int i = 0; i < n; i++) p.Places[i] = new Vector3(Metres(), Metres(), Metres());
			}
			if (p.Activity == ArmActivity.Fulton)
			{
				p.Dress = r.ReadSingle();
				if (p.Dress >= 0)
				{
					p.Origin = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
					p.Facing = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
					p.Left = r.ReadBoolean();
				}
			}
			if (bytes[0] == 4)
			{
				p.Sling = new SlingCue(r.ReadInt32(), r.ReadByte(), r.ReadBoolean(), r.ReadSingle());
				if (!p.Sling.Valid) return null;
			}
			if (bytes[0] == 3 || (bytes[0] == 4 && r.ReadBoolean()))
			{
				if (p.Activity != ArmActivity.Hoist) return null;
				p.HoistSeconds = r.ReadSingle();
				p.HoistYaw = r.ReadSingle();
				if (p.HoistSeconds < 0f) return null;
			}
			return stream.Position == stream.Length && p.Valid ? p : null;
		}
		catch (Exception ex) when (ex is IOException or ArgumentException or FormatException) { return null; }
	}
}

// The network thread coalesces updates. Only the Unity thread looks up players.
public static class ArmPoseSync
{
	private static readonly Dictionary<string, ArmPose> Pending = new();
	public static Action<ArmPose> Send { get; private set; }
	internal static Func<bool> InFulton;
	internal static Action<ArmPose> CaptureDress;
	internal static int Session { get; private set; }

	public static void Reset(Action<ArmPose> send = null)
	{
		lock (Pending)
		{
			Pending.Clear();
			Send = send;
			Session++;
		}
	}

	public static void Receive(ArmPose p)
	{
		if (p == null || !p.Valid) return;
		lock (Pending)
		{
			if (Send == null || (Pending.TryGetValue(p.Owner, out var last) ? last.Number >= p.Number : Pending.Count >= 32)) return;
			Pending[p.Owner] = p;
		}
	}

	internal static void Drain(List<ArmPose> poses)
	{
		lock (Pending)
		{
			poses.Clear();
			foreach (var p in Pending.Values) poses.Add(p);
			Pending.Clear();
		}
	}
}
