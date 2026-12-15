using System;
using System.Numerics;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// In the bind-pose chest frame (+Y up, +Z forward). All dimensions are from
// the visible mesh, in metres. Neither a template id nor the prefab pivot
// determines where a prop sits. The entire result moves with Spine3.
internal readonly struct ExtractionStowFit
{
	internal readonly Vector3 Offset, Centre, Axis;
	internal readonly Quaternion Rotation;
	internal readonly float Length;
	internal readonly int Side;

	private ExtractionStowFit(Vector3 pivot, Vector3 size, int side, bool pack)
	{
		Side = side;
		int longest = size.X > size.Y ? 0 : 1;
		if (size.Z > Get(size, longest)) longest = 2;
		int thin = (longest + 1) % 3;
		int other = (longest + 2) % 3;
		if (Get(size, other) < Get(size, thin)) thin = other;
		Length = Get(size, longest);
		float edge = Math.Clamp(Get(size, thin) * .5f, .018f, .075f);
		// Lower the centre a little on long meshes. Never shrink a modded item
		// or let its prefab origin turn into a long lever above the shoulder.
		float drop = Math.Clamp((Length - .90f) * .25f, 0f, .135f);
		Centre = new Vector3(side * ((pack ? .193f : .135f) + edge), -.074f - drop,
			pack ? -.172f : -.139f);
		Axis = Vector3.Normalize(new Vector3(-side * .155f, 1f, -.145f));
		var normal = new Vector3(side, 0f, pack ? -.24f : -.68f);
		Rotation = Quaternion.Normalize(Frame(Axis, normal) *
			Quaternion.Conjugate(Frame(Unit(longest), Unit(thin))));
		Offset = Centre - Vector3.Transform(pivot, Rotation);
	}

	internal static bool TryFit(Vector3 pivot, Vector3 size, bool second, bool pack, out ExtractionStowFit fit)
	{
		fit = default;
		float length = Math.Max(size.X, Math.Max(size.Y, size.Z));
		if (!(length >= .18f && length <= 2.5f && size.X >= 0 && size.Y >= 0 && size.Z >= 0 &&
		      pivot.LengthSquared() < 100f)) return false;
		fit = new ExtractionStowFit(pivot, size, second ? 1 : -1, pack);
		return true;
	}

	// Rounded webbing path in the same frame, both ends fixed to the display
	// mesh. The central span rolls over the shoulder, clear of the chest ring.
	internal Vector3 StrapPoint(int index) => index switch
	{
		0 => Centre + Axis * Math.Min(.21f, Length * .26f),
		1 => new Vector3(Side * .162f, .180f, -.119f),
		2 => new Vector3(Side * .143f, .234f, -.050f),
		3 => new Vector3(Side * .144f, .239f, .033f),
		4 => new Vector3(Side * .160f, .197f, .108f),
		5 => new Vector3(Side * .201f, .054f, .123f),
		6 => new Vector3(Side * (.022f + Math.Abs(Centre.X)), -.089f, .022f),
		_ => Centre - Axis * Math.Min(.183f, Length * .26f)
	};

	internal Vector3 Webbing(float u, SlingMotion? pose = null)
	{
		u = Math.Clamp(u, 0f, 7f);
		int i = (int)u;
		float t = u - i;
		var a = Sample(Math.Max(0, i - 1), pose);
		var b = Sample(i, pose);
		var c = Sample(Math.Min(7, i + 1), pose);
		var d = Sample(Math.Min(7, i + 2), pose);
		return b + .5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
	}

	private Vector3 Sample(int i, SlingMotion? pose) => pose?.StrapPoint(this, i) ?? StrapPoint(i);

	private static float Get(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;
	private static Vector3 Unit(int i) => i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;

	private static Quaternion Frame(Vector3 y, Vector3 outward)
	{
		Vector3 z = Vector3.Normalize(Vector3.Cross(outward, y));
		Vector3 x = Vector3.Cross(y, z);
		return Quaternion.CreateFromRotationMatrix(new Matrix4x4(
			x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
	}
}
