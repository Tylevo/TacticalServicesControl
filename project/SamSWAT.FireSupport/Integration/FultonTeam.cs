using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

// Slot zero belongs to the caller. Other players can ask for the shared
// launcher or a spare, never for an extraction or a position change.
public enum FultonAsk : byte { Launch, Fit, Fitted, Clip, Clipped, Leave, CaseReady, RetryClip }
public enum FultonSeat : byte { Empty, Fitting, Worn, Clipping, Hooked, Riding }
public sealed class FultonRequest
{
	public int Stream;
	public string Player;
	public FultonAsk Action;
	public bool Valid => Stream > 0 && !string.IsNullOrWhiteSpace(Player) && Player.Length <= 64 && Action <= FultonAsk.RetryClip;
}

public readonly struct FultonPassenger
{
	public readonly Vector3 Offset;
	public readonly float Speed, Load;
	public FultonPassenger(Vector3 offset, float speed, float load)
	{
		Offset = offset;
		Speed = speed;
		Load = load;
	}
	public bool Valid => Offset.LengthSquared() < 40000f && Speed >= 0 && Speed <= 500 && Load >= 0 && Load <= 1;
}

public sealed class FultonTeam
{
	public const int Spares = 3;
	public string Launcher = "";
	public readonly string[] Members = { "", "", "" };
	public readonly FultonSeat[] State = new FultonSeat[Spares];
	private readonly float[] _since = new float[Spares];
	public bool Launch, Fit, Clip, Towing, Success;
	public float Heading, Brace, Tau, Duration;
	public float Taut, Lift;
	public readonly FultonPassenger[] Passengers = new FultonPassenger[Spares];
	public Vector3 Site, Root;

	public int Find(string id) => string.IsNullOrEmpty(id) ? -1 : Array.IndexOf(Members, id);
	public bool Valid
	{
		get
		{
			if (Launcher == null || Launcher.Length > 64 || !(Math.Abs(Heading) <= 720 && Math.Abs(Brace) <= 7200 &&
			    Math.Abs(Tau) <= 7200 && Duration >= 0 && Duration <= 600 &&
			    Taut >= 0 && Taut <= 600 && Lift >= 0 && Lift <= 600 &&
			    Site.LengthSquared() < 1e9f && Root.LengthSquared() < 1e9f)) return false;
			for (int i = 0; i < Spares; i++)
				if (!Passengers[i].Valid || Members[i] == null || Members[i].Length > 64 || State[i] > FultonSeat.Riding ||
				    (State[i] == FultonSeat.Empty) != (Members[i].Length == 0) ||
				    (Members[i].Length > 0 && Find(Members[i]) != i)) return false;
			return true;
		}
	}

	public bool Changed(FultonTeam old)
	{
		if (old == null || old.Launcher != Launcher || old.Launch != Launch || old.Fit != Fit ||
		    old.Clip != Clip || old.Towing != Towing || old.Success != Success) return true;
		for (int i = 0; i < Spares; i++)
			if (Members[i] != old.Members[i] || State[i] != old.State[i]) return true;
		return false;
	}

	public FultonTeam Copy()
	{
		var t = new FultonTeam { Launcher = Launcher, Launch = Launch, Fit = Fit, Clip = Clip,
			Towing = Towing, Success = Success, Site = Site, Root = Root, Heading = Heading, Brace = Brace, Tau = Tau, Duration = Duration,
			Taut = Taut, Lift = Lift };
		Passengers.CopyTo(t.Passengers, 0);
		Members.CopyTo(t.Members, 0);
		State.CopyTo(t.State, 0);
		return t;
	}

	public bool Apply(FultonRequest r, int scene, float clock, bool nearby)
	{
		if (r == null || !r.Valid || r.Action == FultonAsk.CaseReady || r.Stream != scene || Success || Towing || !float.IsFinite(clock)) return false;
		int i = Find(r.Player);
		if (r.Action == FultonAsk.Leave && i >= 0 && State[i] != FultonSeat.Riding) { Clear(i); return true; }
		// If the local animation could not start, the vest is still on. Roll
		// back only the pending clip. A completed attachment cannot be undone.
		if (r.Action == FultonAsk.RetryClip && i >= 0 && State[i] == FultonSeat.Clipping && clock < Brace)
		{
			State[i] = FultonSeat.Worn;
			_since[i] = clock;
			return true;
		}
		if (!nearby || clock >= Brace) return false;
		if (r.Action == FultonAsk.Launch && Launch && Launcher.Length == 0 && i < 0)
		{
			Launcher = r.Player;
			Launch = false;
			return true;
		}
		if (r.Action == FultonAsk.Fit && Fit && i < 0)
		{
			i = Array.IndexOf(Members, "");
			if (i < 0) return false;
			Members[i] = r.Player;
			State[i] = FultonSeat.Fitting;
		}
		else
		{
			if (i < 0) return false;
			switch (r.Action)
			{
				case FultonAsk.Fitted when State[i] == FultonSeat.Fitting && clock - _since[i] >= 5f:
					State[i] = FultonSeat.Worn; break;
				case FultonAsk.Clip when State[i] == FultonSeat.Worn && Clip:
					State[i] = FultonSeat.Clipping; break;
				case FultonAsk.Clipped when State[i] == FultonSeat.Clipping && clock - _since[i] >= 1.8f:
					State[i] = FultonSeat.Hooked; break;
				default: return false;
			}
		}
		_since[i] = clock;
		return true;
	}

	public void Check(int i, float clock, bool present, bool boarding)
	{
		if (State[i] == FultonSeat.Empty || State[i] == FultonSeat.Riding) return;
		if (!present || (boarding && State[i] != FultonSeat.Hooked) ||
		    (State[i] == FultonSeat.Fitting && clock - _since[i] > 24f) ||
		    (State[i] == FultonSeat.Clipping && clock - _since[i] > 9f)) Clear(i);
		else if (boarding) State[i] = FultonSeat.Riding;
	}

	private void Clear(int i)
	{
		Members[i] = "";
		State[i] = FultonSeat.Empty;
		_since[i] = 0f;
	}

	internal void Write(BinaryWriter w)
	{
		w.Write(Launcher);
		w.Write(Launch); w.Write(Fit); w.Write(Clip); w.Write(Towing); w.Write(Success);
		w.Write(Heading); w.Write(Brace); w.Write(Tau); w.Write(Duration);
		w.Write(Taut); w.Write(Lift);
		w.Write(Site.X); w.Write(Site.Y); w.Write(Site.Z);
		w.Write(Root.X); w.Write(Root.Y); w.Write(Root.Z);
		foreach (var p in Passengers)
		{
			w.Write(p.Offset.X); w.Write(p.Offset.Y); w.Write(p.Offset.Z);
			w.Write(p.Speed); w.Write(p.Load);
		}
		for (int i = 0; i < Spares; i++) { w.Write(Members[i]); w.Write((byte)State[i]); }
	}

	internal static FultonTeam Read(BinaryReader r)
	{
		Vector3 Point() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
		var team = new FultonTeam
		{
			Launcher = r.ReadString(), Launch = r.ReadBoolean(), Fit = r.ReadBoolean(), Clip = r.ReadBoolean(),
			Towing = r.ReadBoolean(), Success = r.ReadBoolean(), Heading = r.ReadSingle(), Brace = r.ReadSingle(),
			Tau = r.ReadSingle(), Duration = r.ReadSingle(), Taut = r.ReadSingle(), Lift = r.ReadSingle(),
			Site = Point(), Root = Point()
		};
		for (int i = 0; i < Spares; i++)
			team.Passengers[i] = new FultonPassenger(Point(), r.ReadSingle(), r.ReadSingle());
		for (int i = 0; i < Spares; i++) { team.Members[i] = r.ReadString(); team.State[i] = (FultonSeat)r.ReadByte(); }
		return team;
	}
}

public static class FultonRequests
{
	private static readonly Queue<FultonRequest> Inbox = new();
	public static Action<FultonRequest> Send { get; private set; }
	public static void Reset(Action<FultonRequest> send = null)
	{
		lock (Inbox) { Send = send; Inbox.Clear(); }
	}
	public static void Receive(FultonRequest r)
	{
		if (r == null || !r.Valid) return;
		lock (Inbox) if (Inbox.Count < 32) Inbox.Enqueue(r);
	}
	public static FultonRequest Take()
	{
		lock (Inbox) return Inbox.Count > 0 ? Inbox.Dequeue() : null;
	}
}
