using Comfort.Common;
using EFT;
using System;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using UnityEngine;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

internal sealed class FultonTeammates : IDisposable
{
	private readonly Rider[] _riders = new Rider[FultonTeam.Spares];
	private bool _warned;

	internal static Player Find(string id)
	{
		var world = Singleton<GameWorld>.Instance;
		if (world != null && !string.IsNullOrEmpty(id))
			foreach (var p in world.AllAlivePlayersList)
				if (p != null && !p.IsYourPlayer && !p.IsAI && p.ProfileId == id) return p;
		return null;
	}

	internal void Draw(FultonSceneFrame frame, FultonKitProp kit, float dt, string local, FultonTether rope)
	{
		try
		{
			var team = frame.Team;
			if (team == null || kit?.HarnessCase == null) return;
			for (int i = 0; i < _riders.Length; i++)
			{
				var id = team.Members[i];
				kit.HarnessCase.Reserve(i, id.Length > 0);
				if (id.Length > 0 && team.State[i] >= FultonSeat.Worn && kit.HarnessCase.PlayTime < 1f)
					kit.HarnessCase.Open(FultonDonning.Duration);
				if (_riders[i] != null && (_riders[i].Player == null || _riders[i].Player.ProfileId != id))
				{
					_riders[i].Dispose();
					_riders[i] = null;
				}
				if (id.Length == 0 || id == local) continue;
				if (_riders[i] == null)
				{
					var p = Find(id);
					if (p == null) continue;
					_riders[i] = new Rider(p);
				}
				_riders[i].Draw(frame, team.State[i], kit, dt, i, rope);
			}
		}
		catch (Exception ex)
		{
			// A missing remote outfit must never stop the flight or team updates.
			if (!_warned) FireSupportPlugin.LogSource?.LogWarning($"TSC Fulton spare harness display: {ex}");
			_warned = true;
		}
	}

	internal static Vector3 Junction(FultonSceneFrame f, FultonKitProp kit, FultonTether rope, int slot)
	{
		if (f.Team?.Towing != true || !f.Has(FultonView.Line)) return kit.LineOrigin;
		var lower = new Vector3(f.Lower.X, f.Lower.Y, f.Lower.Z);
		Vector3 junction = lower;
		if (rope != null && f.Has(FultonView.Caught))
			junction = Vector3.Lerp(lower, rope.Branch(lower), FultonAirborne.Smooth((f.Team.Tau - f.Team.Taut) / .36f));
		for (int i = slot - 1; i >= 0; i--)
		{
			if (f.Team.State[i] != FultonSeat.Riding) continue;
			var offset = f.Team.Passengers[i].Offset;
			junction = lower + new Vector3(offset.X, offset.Y, offset.Z);
			break;
		}
		return Vector3.Lerp(kit.LineOrigin, junction, FultonAirborne.TakeUp(f.Team.Tau));
	}

	private static Vector3 Ring(Transform chest)
	{
		var ring = HoistBodyPose.RingInSpine3;
		return chest.TransformPoint(new Vector3(ring.X, ring.Y, ring.Z));
	}

	// RemoteArmPresenter has already applied the interpolated joints to a visual-only copy.
	// Match the chest socket to this frame of the rope. The network player's root, controller
	// and EFT skeleton stay entirely under Fika's control.
	internal static void Anchor(Player player, Transform[] bones, FultonSceneFrame f, int slot)
	{
		if (bones == null || f.Team?.Towing != true || !f.Has(FultonView.Line) ||
		    RemoteArmPresenter.LastPose(player)?.Activity != ArmActivity.Fulton ||
		    bones[0] == null || bones[0] == player.PlayerBones?.Pelvis?.Original) return;
		var chest = bones[(int)FultonBone.Spine3];
		if (chest == null) return;
		var aim = f.Lower + FultonAirborne.Offset(f.Team, slot);
		var delta = new Vector3(aim.X, aim.Y, aim.Z) - Ring(chest);
		bones[0].position += delta * FultonAirborne.LiftBlend(f.Team, slot);
	}

	private sealed class Rider : IDisposable
	{
		internal readonly Player Player;
		private Transform _pelvis;
		private FultonRescueHarness _vest;
		private FultonTether _line;
		private Transform _chest;
		internal Rider(Player p) => Player = p;

		internal void Draw(FultonSceneFrame f, FultonSeat state, FultonKitProp kit, float dt, int slot, FultonTether rope)
		{
			var pose = RemoteArmPresenter.LastPose(Player);
			bool dressing = state == FultonSeat.Fitting && pose != null && pose.Dress >= 0;
			if (!dressing && state == FultonSeat.Fitting) return;
			var bones = RemoteArmPresenter.VisualBones(Player);
			var pelvis = bones == null ? Player.PlayerBones?.Pelvis?.Original : bones[0];
			if (pelvis == null) return;
			if (_vest == null || _pelvis != pelvis)
			{
				_vest?.Dispose();
				_vest = null;
				if (bones == null)
				{
					bones = new Transform[FultonSkeleton.Count];
					bones[0] = pelvis;
					for (int j = 1; j < bones.Length; j++)
					{
						var b = (FultonBone)j;
						bones[j] = bones[(int)FultonSkeleton.Parent(b)].Find(FultonSkeleton.Name(b));
						if (bones[j] == null) return;
					}
				}
				_pelvis = pelvis;
				_chest = bones[(int)FultonBone.Spine3];
				_vest = FultonRescueHarness.Create(Player, bones, true);
			}
			if (dressing && _vest.FromCase)
			{
				if (pose.Dress > 0f) kit.HarnessCase.Open(FultonDonning.Duration * pose.Dress / FultonDressing.Last);
				var v = pose.Origin;
				var q = pose.Facing;
				_vest.DrawCase(pose.Dress, Player.Position + new Vector3(v.X, v.Y, v.Z), new Quaternion(q.X,q.Y,q.Z,q.W), pose.Left);
				return;
			}
			if (state == FultonSeat.Riding) Anchor(Player, bones, f, slot);
			_vest.Finish();
			_vest.Update();
			if (state < FultonSeat.Hooked || _chest == null) return;
			_line ??= new FultonTether();
			bool caught = f.Team.Towing && f.Has(FultonView.Caught) && FultonAirborne.RiderTime(f.Team, slot) >= f.Team.Taut;
			_line.Draw(Ring(_chest), Junction(f, kit, rope, slot), caught ? .008f : .08f, Vector3.zero, dt);
		}

		public void Dispose()
		{
			_vest?.Dispose();
			_line?.Dispose();
		}
	}

	public void Dispose()
	{
		foreach (var rider in _riders) rider?.Dispose();
	}
}
