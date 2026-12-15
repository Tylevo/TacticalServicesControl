using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Integration;

// Only physical, observable state crosses the network. No requests, local camera,
// inventory, player controls or extraction commands belong in the scene stream.
[Flags]
public enum FultonView
{
	End = 1, Plane = 2, LandingLights = 4, Kit = 8, Drop = 16, NativeChute = 32,
	Landed = 64, Hiss = 128, Fired = 256, Balloon = 512, Lamps = 1024,
	Line = 2048, Fairlead = 4096, Lead = 8192, Caught = 16384, Dressing = 32768,
	Worn = 65536, Clip = 131072, Released = 262144
}

public sealed class FultonSceneFrame
{
	public int Stream, Number;
	public FultonTeam Team;
	public string Owner = string.Empty;
	public FultonView Flags;
	public float Time, Clock, PassAge, FlareAge, LaunchAge, Scale, Pull, Step, CaseTime, Open, Collapse, Opening, Landed, Slack, DressFrame;
	public int Passes, Flares, Kind, Side, ClipSide;
	public Vector3 Plane, Kit, Balloon, Velocity, Away, Lower, Upper, Via, Sway, Ring, DressOrigin, Wind;
	public Quaternion Heading = Quaternion.Identity, KitTurn = Quaternion.Identity,
		BalloonTurn = Quaternion.Identity, DressFacing = Quaternion.Identity;

	public bool Has(FultonView bit) => (Flags & bit) != 0;
	public bool Valid => Stream > 0 && Number > 0 && Time >= 0 && Time <= 7200 &&
		(Team == null || Team.Valid) && Owner != null && Owner.Length > 0 && Owner.Length <= 64 && (int)Flags > 0 && (int)Flags < (1 << 19) &&
		Kind >= 0 && Kind <= 2 && Side >= -1 && Side <= 1 && ClipSide >= 0 && ClipSide <= 4 &&
		Passes >= 0 && Passes <= 64 && Flares >= 0 && Flares <= 256 &&
		Math.Abs(Step) <= .13f && Open >= 0 && Open <= 1 && Collapse >= 0 && Collapse <= 1 &&
		Scale >= 0 && Scale <= 1.01f && Pull >= 0 && Pull <= 2 && DressFrame >= 0 && DressFrame <= 870 &&
		Slack >= 0 && Slack < 5000 && Math.Abs(Clock) < 7200 && Math.Abs(LaunchAge) < 7200 &&
		PassAge >= 0 && PassAge < 7200 && FlareAge >= 0 && FlareAge < 7200 &&
		Math.Abs(Opening) < 7200 && Math.Abs(Landed) < 7200 && CaseTime >= 0 && CaseTime < 7200 &&
		Ok(Plane) && Ok(Kit) && Ok(Balloon) && Ok(Velocity) && Ok(Away) && Ok(Lower) && Ok(Upper) &&
		Ok(Via) && Ok(Sway) && Ok(Ring) && Ok(DressOrigin) && Ok(Wind) &&
		Unit(Heading) && Unit(KitTurn) && Unit(BalloonTurn) && Unit(DressFacing);

	private static bool Ok(Vector3 p) => p.LengthSquared() < 1e9f;
	private static bool Unit(Quaternion q) => Math.Abs(q.LengthSquared() - 1f) < .02f;

	// Transitions travel reliably. Every position sample is complete on its own.
	public bool Changed(FultonSceneFrame previous) => previous == null || Stream != previous.Stream ||
		(Team == null ? previous.Team != null : Team.Changed(previous.Team)) || Flags != previous.Flags || Passes != previous.Passes || Flares != previous.Flares;

	public const byte Version = 3;
	public const int MaxBytes = 1100;
	public byte[] Encode()
	{
		using var stream = new MemoryStream(MaxBytes);
		using var w = new BinaryWriter(stream);
		void V(Vector3 p) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
		void Q(Quaternion q) { w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W); }
		w.Write(Version); w.Write(Stream); w.Write(Number); w.Write(Time); w.Write(Owner); w.Write((int)Flags);
		w.Write(Clock); w.Write(Passes); w.Write(PassAge); w.Write(Flares); w.Write(FlareAge); w.Write(Kind);
		w.Write(Side); w.Write(ClipSide); w.Write(Step); w.Write(CaseTime); w.Write(LaunchAge); w.Write(Scale); w.Write(Pull);
		w.Write(Open); w.Write(Collapse); w.Write(Opening); w.Write(Landed); w.Write(Slack); w.Write(DressFrame);
		V(Plane); Q(Heading); V(Kit); Q(KitTurn); V(Balloon); Q(BalloonTurn); V(Velocity); V(Away);
		V(Lower); V(Upper); V(Via); V(Sway); V(Ring); V(DressOrigin); Q(DressFacing); V(Wind);
		w.Write(Team != null);
		Team?.Write(w);
		return stream.ToArray();
	}

	public static FultonSceneFrame Decode(byte[] data)
	{
		if (data == null || data.Length == 0 || data.Length > MaxBytes || data[0] != Version) return null;
		try
		{
			using var stream = new MemoryStream(data, 1, data.Length - 1, writable: false);
			using var r = new BinaryReader(stream);
			float F() => r.ReadSingle();
			Vector3 V() => new(F(), F(), F());
			Quaternion Q() => new(F(), F(), F(), F());
			var frame = new FultonSceneFrame
			{
				Stream = r.ReadInt32(), Number = r.ReadInt32(), Time = F(), Owner = r.ReadString(), Flags = (FultonView)r.ReadInt32(),
				Clock = F(), Passes = r.ReadInt32(), PassAge = F(), Flares = r.ReadInt32(), FlareAge = F(), Kind = r.ReadInt32(),
				Side = r.ReadInt32(), ClipSide = r.ReadInt32(), Step = F(), CaseTime = F(), LaunchAge = F(), Scale = F(), Pull = F(),
				Open = F(), Collapse = F(), Opening = F(), Landed = F(), Slack = F(), DressFrame = F(),
				Plane = V(), Heading = Q(), Kit = V(), KitTurn = Q(), Balloon = V(), BalloonTurn = Q(), Velocity = V(), Away = V(),
				Lower = V(), Upper = V(), Via = V(), Sway = V(), Ring = V(), DressOrigin = V(), DressFacing = Q(), Wind = V()
			};
			if (r.ReadBoolean()) frame.Team = FultonTeam.Read(r);
			return stream.Position == stream.Length && frame.Valid ? frame : null;
		}
		catch (Exception e) when (e is IOException or ArgumentException or FormatException) { return null; }
	}

	internal FultonSceneFrame Blend(FultonSceneFrame next, float t)
	{
		if (t <= 0) return this;
		if (t >= 1) return next;
		float Mix(float a, float b) => a + (b - a) * t;
		var f = (FultonSceneFrame)MemberwiseClone();
		var common = Flags & next.Flags;
		f.Time = Mix(Time, next.Time);
		f.Clock = Mix(Clock, next.Clock);
		if (Team != null && next.Team != null && Team.Towing == next.Team.Towing)
		{
			f.Team = Team.Copy();
			f.Team.Tau = Mix(Team.Tau, next.Team.Tau);
			for (int i = 0; i < FultonTeam.Spares; i++)
			{
				if (Team.State[i] != FultonSeat.Riding || Team.Members[i] != next.Team.Members[i]) continue;
				var a = Team.Passengers[i];
				var b = next.Team.Passengers[i];
				f.Team.Passengers[i] = new FultonPassenger(Vector3.Lerp(a.Offset, b.Offset, t),
					Mix(a.Speed, b.Speed), Mix(a.Load, b.Load));
			}
			f.Team.Root = Vector3.Lerp(Team.Root, next.Team.Root, t);
		}
		if ((common & FultonView.Plane) != 0)
		{
			f.Plane = Vector3.Lerp(Plane, next.Plane, t);
			f.Heading = Quaternion.Slerp(Heading, next.Heading, t);
		}
		if ((common & FultonView.Kit) != 0)
		{
			f.Kit = Vector3.Lerp(Kit, next.Kit, t);
			f.KitTurn = Quaternion.Slerp(KitTurn, next.KitTurn, t);
			f.Pull = Mix(Pull, next.Pull);
			f.CaseTime = Mix(CaseTime, next.CaseTime);
			f.Open = Mix(Open, next.Open);
			f.Collapse = Mix(Collapse, next.Collapse);
			f.Opening = Mix(Opening, next.Opening);
			f.Velocity = Vector3.Lerp(Velocity, next.Velocity, t);
			if ((common & FultonView.Landed) != 0) f.Landed = Mix(Landed, next.Landed);
			if ((common & FultonView.Fired) != 0) f.LaunchAge = Mix(LaunchAge, next.LaunchAge);
		}
		if ((common & FultonView.Balloon) != 0)
		{
			f.Balloon = Vector3.Lerp(Balloon, next.Balloon, t);
			f.BalloonTurn = Quaternion.Slerp(BalloonTurn, next.BalloonTurn, t);
			f.Scale = Mix(Scale, next.Scale);
		}
		if ((common & FultonView.Line) != 0 && Has(FultonView.Caught) == next.Has(FultonView.Caught))
		{
			f.Lower = Vector3.Lerp(Lower, next.Lower, t);
			f.Upper = Vector3.Lerp(Upper, next.Upper, t);
			f.Slack = Mix(Slack, next.Slack);
			f.Sway = Vector3.Lerp(Sway, next.Sway, t);
			if ((common & FultonView.Fairlead) != 0) f.Via = Vector3.Lerp(Via, next.Via, t);
			if ((common & FultonView.Lead) != 0) f.Ring = Vector3.Lerp(Ring, next.Ring, t);
		}
		if ((common & FultonView.Dressing) != 0)
		{
			f.DressFrame = Mix(DressFrame, next.DressFrame);
			f.DressOrigin = Vector3.Lerp(DressOrigin, next.DressOrigin, t);
			f.DressFacing = Quaternion.Slerp(DressFacing, next.DressFacing, t);
		}
		return f;
	}
}

// A tenth of a second of history smooths out LAN jitter. Reject old poses
// even when a reliable transition arrives behind a newer position sample.
public static class FultonSceneSync
{
	private static readonly List<FultonSceneFrame> Frames = new(10);
	private static int _stream, _number;
	private static float _latest, _play, _silent;
	private static bool _client, _ended;
	private static volatile int _badVersion;
	private static FultonSceneFrame _completion;
	private static string _owner;
	public static Action<FultonSceneFrame, bool> Publish { get; private set; }

	public static void EnableClientRelay(Action<FultonSceneFrame, bool> relay)
	{
		lock (Frames) if (_client) Publish = relay;
	}

	public static void Reset(bool client = false, Action<FultonSceneFrame, bool> send = null)
	{
		lock (Frames)
		{
			Frames.Clear();
			_stream = _number = 0;
			_latest = _play = _silent = 0;
			_owner = null;
			_ended = false;
			_client = client;
			_badVersion = 0;
			_completion = null;
			Publish = client ? null : send;
		}
	}

	// Packet callbacks cannot display Unity notifications. Release one warning
	// per raid for the spectator to show on the game thread.
	public static void ReportVersionMismatch(byte version)
	{
		if (version == 0 || version == FultonSceneFrame.Version) return;
		lock (Frames)
			if (_client && _badVersion == 0) _badVersion = version;
	}

	public static int TakeVersionMismatch()
	{
		if (_badVersion <= 0) return 0;
		lock (Frames)
		{
			if (_badVersion <= 0) return 0;
			int version = _badVersion;
			_badVersion = -1;
			return version;
		}
	}

	public static void Receive(FultonSceneFrame f)
	{
		if (f == null || !f.Valid) return;
		lock (Frames)
		{
			if (!_client || f.Stream < _stream) return;
			if (f.Stream != _stream)
			{
				Frames.Clear();
				_stream = f.Stream;
				_completion = null;
				_owner = f.Owner;
				_latest = _number = 0;
				_ended = false;
			}
			if (_ended || f.Owner != _owner || f.Number <= _number || f.Time < _latest) return;
			_number = f.Number;
			_latest = f.Time;
			_silent = 0;
			if (f.Team?.Success == true && _completion == null) _completion = f;
			if (f.Has(FultonView.End))
			{
				_ended = true;
				Frames.Clear();
				return;
			}
			if (Frames.Count == 0) _play = f.Time - .10f;
			if (Frames.Count >= 10) Frames.RemoveAt(0);
			Frames.Add(f);
		}
	}

	public static FultonSceneFrame Sample(float dt)
	{
		lock (Frames)
		{
			// Do not lose the host's final confirmation if End arrived in the same frame.
			if (_completion != null)
			{
				var final = _completion;
				_completion = null;
				Frames.Clear();
				_ended = true;
				return final;
			}
			if (Frames.Count == 0) return null;
			if ((_silent += Math.Min(.25f, Math.Max(dt, 0f))) > 4f)
			{
				Frames.Clear();
				return null;
			}
			float drift = _latest - _play - .10f;
			_play = Math.Max(_latest - .30f, Math.Min(_latest, _play + Math.Max(dt, 0) * (1f + Math.Clamp(drift, -.10f, .10f))));
			while (Frames.Count > 1 && _play >= Frames[1].Time) Frames.RemoveAt(0);
			var a = Frames[0];
			if (Frames.Count == 1 || _play <= a.Time) return a;
			return a.Blend(Frames[1], (_play - a.Time) / (Frames[1].Time - a.Time));
		}
	}
}
