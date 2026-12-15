using SamSWAT.FireSupport.ArysReloaded.Unity;
using System.Numerics;
using System.Text.Json;

/// <summary>
/// The hoist props' payload (extras/hoist-assets, shipped in CopyToOutput/assets/content/hoist): the
/// meshes are whole, their faces wind as their normals point, every texture is there, and the places
/// the game code relies on agree with it: the hook's seat with the pose's ring, the master link and
/// the left strap's D-ring end with the pose, the straps' lengths with what they join, the leg
/// loops with the fit's thigh lines, and the hoist unit's boom with the hoist's numbers.
/// </summary>
internal static class HoistPropPayloadTests
{
	private const string Folder = "project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist";
	private const float Mm = 0.001f;

	[RegressionTest]
	private static void ThePayloadIsWholeAndEveryTextureIsThere()
	{
		CheckPayload("hoist_props.json", ["Boom", "Harness", "Hook", "Seat"]);
		CheckPayload("hoist_props_v2.json", ["Harness", "Seat"]);
		CheckPayload("hoist_cargo.json", ["Cargo"]);
	}

	private static void CheckPayload(string filename, string[] expectedAssets)
	{
		using JsonDocument payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath, filename)));
		JsonElement root = payload.RootElement;
		AssertEx.Equal(1, root.GetProperty("schema").GetInt32());
		AssertEx.Equal("TSC_HOIST_PROPS", root.GetProperty("root").GetString());
		JsonElement assets = root.GetProperty("assets");
		AssertEx.SequenceEqual(expectedAssets,
			assets.EnumerateObject().Select(a => a.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray(), filename);
		foreach (JsonProperty material in root.GetProperty("materials").EnumerateObject())
		{
			if (filename == "hoist_cargo.json")
			{
				float[] tint = Floats(material.Value.GetProperty("tint"));
				AssertEx.True(tint.Length == 4 && tint.All(v => v >= 0 && v <= 1), "valid cargo finish");
			}
			foreach (string key in new[] { "texture", "normal", "metallicGloss" })
			{
				string file = material.Value.GetProperty(key).GetString()!;
				AssertEx.True(file.StartsWith("hoist_", StringComparison.Ordinal) && !file.Contains('/') && !file.Contains('\\'), $"{material.Name} {key}: {file}");
				AssertEx.True(File.Exists(Path.Combine(FolderPath, file)), $"{material.Name} {key}: {file} is shipped");
				AssertEx.True(new FileInfo(Path.Combine(FolderPath, file)).Length is > 0 and <= 8 * 1024 * 1024, $"{file} fits texture loader");
			}
		}

		foreach (JsonProperty asset in assets.EnumerateObject())
		{
			int triangles = 0;
			foreach (JsonElement part in asset.Value.GetProperty("parts").EnumerateArray())
			{
				string name = $"{asset.Name}.{part.GetProperty("name").GetString()}";
				JsonElement mesh = part.GetProperty("mesh");
				int count = mesh.GetProperty("vertexCount").GetInt32();
				float[] positions = Floats(mesh.GetProperty("positions"));
				float[] normals = Floats(mesh.GetProperty("normals"));
				int[] indices = mesh.GetProperty("indices").EnumerateArray().Select(e => e.GetInt32()).ToArray();
				AssertEx.True(count > 0 && positions.Length == 3 * count && normals.Length == 3 * count &&
				              mesh.GetProperty("uv").GetArrayLength() == 2 * count, $"{name}: {count} vertices, each with a place, a normal and a UV");
				AssertEx.True(indices.Length % 3 == 0 && indices.All(i => i >= 0 && i < count), $"{name}: whole triangles of its own vertices");
				AssertEx.True(positions.All(float.IsFinite) && normals.All(float.IsFinite), $"{name}: finite numbers");
				foreach (JsonElement sub in mesh.GetProperty("submeshes").EnumerateArray())
				{
					string id = sub.GetProperty("material").GetString()!;
					AssertEx.True(root.GetProperty("materials").TryGetProperty(id, out _), $"{name}: atlas {id} in {filename}");
				}

				triangles += indices.Length / 3;

				// Unity draws a face whose corners turn clockwise seen from its front: the faces wind as the normals point.
				int agree = 0;
				int faces = 0;
				for (int t = 0; t < indices.Length; t += 3)
				{
					Vector3 a = At(positions, indices[t]);
					Vector3 b = At(positions, indices[t + 1]);
					Vector3 c = At(positions, indices[t + 2]);
					Vector3 face = Vector3.Cross(b - a, c - a);
					if (face.LengthSquared() < 1e-14f)
					{
						continue;
					}

					faces++;
					Vector3 normal = At(normals, indices[t]) + At(normals, indices[t + 1]) + At(normals, indices[t + 2]);
					if (Vector3.Dot(face, normal) > 0f)
					{
						agree++;
					}
				}

				AssertEx.True(agree >= 0.95f * faces, $"{name}: {agree} of {faces} faces wind as their normals point");
			}

			AssertEx.Equal(asset.Value.GetProperty("triangles").GetInt32(), triangles, $"{asset.Name}: its triangle count");
		}
	}

	[RegressionTest]
	private static void TheV2HarnessRetainsThePoseAndStrapPivots()
	{
		using JsonDocument payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath, "hoist_props_v2.json")));
		JsonElement chest = payload.RootElement.GetProperty("assets").GetProperty("Harness");
		JsonElement seat = payload.RootElement.GetProperty("assets").GetProperty("Seat");
		AssertNear(HoistBodyPoseV2.RingInHarness, Anchor(chest, "LinkSeat"), Mm, "the v2 pose meets the shared hook");
		Vector3 bottom = FultonSkeleton.BindPosition(FultonBone.Spine3) - FultonSkeleton.BindPosition(FultonBone.Pelvis)
			+ Anchor(chest, "LinkBottom");
		AssertNear(bottom, Anchor(seat, "RiserTop"), Mm, "the seat reaches the lower bow in the bind pose");

		// HoistHarnessProp stretches these pieces along local Z, using the mesh extent as the original length.
		foreach (var (prop, part, target) in new[]
		         {
			         (chest, "RiserLeft", "RiserSeatLeft"), (chest, "RiserRight", "RiserSeatRight"),
			         (seat, "SpanRiser", "RiserTop"), (seat, "SpanLegLeft", "LegTieLeft"), (seat, "SpanLegRight", "LegTieRight"),
		         })
		{
			JsonElement span = Part(prop, part);
			Vector3 end = Position(span) + Vector3.Transform(Vector3.UnitZ, Rotation(span)) * MaxZ(span);
			AssertNear(Anchor(prop, target), end, Mm, $"{part} meets {target}");
		}
	}

	[RegressionTest]
	private static void TheHookAndTheHarnessMeetWhereThePoseHasThem()
	{
		using JsonDocument payload = Load();
		JsonElement assets = payload.RootElement.GetProperty("assets");
		JsonElement hook = assets.GetProperty("Hook");
		AssertNear(Vector3.Zero, Anchor(hook, "CableEnd"), Mm, "the cable ends at the hook's top");
		AssertNear(new Vector3(0f, -HoistBodyPose.RingBelowHookTop, 0f), Anchor(hook, "Seat"), Mm, "the hook's seat is where the pose hangs the ring");
		float lowest = Floats(Part(hook, "Body").GetProperty("mesh").GetProperty("positions")).Where((_, i) => i % 3 == 1).Min();
		AssertEx.True(lowest < -0.24f && lowest > -0.26f, $"the hook is 0.25 m long (HoistVisual.HookLength; {-lowest:0.000} m)");

		JsonElement harness = assets.GetProperty("Harness");
		AssertNear(HoistBodyPose.RingInHarness, Anchor(harness, "LinkSeat"), Mm, "the master link's seat is the pose's ring");
		AssertNear(HoistBodyPose.LeftRiserSeat, Anchor(harness, "RiserSeatLeft"), Mm, "the left strap's D-ring end is where the left hand reaches");
		AssertNear(HoistBodyPose.LeftRiserEnd, Position(Part(harness, "RiserLeft")), Mm, "the left strap ends at the link where the pose has it");
		foreach (string name in new[] { "Body", "Ring", "RingLeft", "Link", "RiserLeft", "RiserRight", "StrapLeft", "StrapRight" })
		{
			Part(harness, name);
		}

		// Each chest strap is made from the link to its D-ring end: the game turns and stretches it to where the fit moves the ring.
		foreach ((string riser, string seat) in new[] { ("RiserLeft", "RiserSeatLeft"), ("RiserRight", "RiserSeatRight") })
		{
			JsonElement part = Part(harness, riser);
			Vector3 toward = Vector3.Transform(Vector3.UnitZ, Rotation(part));
			Vector3 d = Anchor(harness, seat) - Position(part);
			AssertEx.True(Vector3.Dot(toward, Vector3.Normalize(d)) > 0.999f, $"{riser} points along +Z to its D-ring");
			AssertEx.Near(d.Length(), MaxZ(part), 0.002f, $"{riser} is made as long as it reaches");
		}
	}

	[RegressionTest]
	private static void TheSitHarnessStrapsReachWhatTheyJoinAndTheLoopsAreRoundTheFitsThighs()
	{
		using JsonDocument payload = Load();
		JsonElement seat = payload.RootElement.GetProperty("assets").GetProperty("Seat");
		foreach (string name in new[] { "Body", "Belt", "LoopLeft", "LoopRight", "SpanLegLeft", "SpanLegRight", "SpanRiser" })
		{
			Part(seat, name);
		}

		// The third lifting strap reaches the master link's bottom bow, carried from Spine3 to the pelvis as the bind pose has them.
		Vector3 linkBottom = FultonSkeleton.BindPosition(FultonBone.Spine3) - FultonSkeleton.BindPosition(FultonBone.Pelvis) +
		                     HoistBodyPose.RingInHarness - new Vector3(0f, 0.065f, 0f);
		AssertNear(linkBottom, Anchor(seat, "RiserTop"), 0.003f, "the seat's riser goes to the master link's bottom bow");
		foreach ((string span, Vector3 target) in new[]
		         {
			         ("SpanLegLeft", Anchor(seat, "LegTieLeft")), ("SpanLegRight", Anchor(seat, "LegTieRight")), ("SpanRiser", Anchor(seat, "RiserTop")),
		         })
		{
			JsonElement part = Part(seat, span);
			Vector3 d = target - Position(part);
			Vector3 toward = Vector3.Transform(Vector3.UnitZ, Rotation(part));
			AssertEx.True(Vector3.Dot(toward, Vector3.Normalize(d)) > 0.999f, $"{span} points along +Z to what it joins");
			AssertEx.Near(d.Length(), MaxZ(part), 0.002f, $"{span} is made as long as it reaches (the game stretches it from there)");
			AssertEx.True(MinZ(part) > -0.005f, $"{span} starts at its pivot");
		}

		// The leg loops are round the thighs the fit measures: all the way round the thigh's line, about 0.124 m out
		// (a loop off the line would be nearer it on one side and further on the other).
		foreach (bool left in new[] { true, false })
		{
			HoistBandFit.LoopFrame(left, out Vector3 centre, out Vector3 axis);
			float[] positions = Floats(Part(seat, left ? "LoopLeft" : "LoopRight").GetProperty("mesh").GetProperty("positions"));
			var radii = new List<float>();
			for (int i = 0; i < positions.Length; i += 3)
			{
				Vector3 d = new Vector3(positions[i], positions[i + 1], positions[i + 2]) - centre;
				radii.Add((d - axis * Vector3.Dot(d, axis)).Length());
			}

			radii.Sort();
			float near = radii[radii.Count / 10];
			float median = radii[radii.Count / 2];
			float far = radii[radii.Count * 9 / 10];
			string side = left ? "left" : "right";
			AssertEx.True(median > 0.115f && median < 0.135f, $"the {side} loop is {median:0.000} m round (made 0.124 m)");
			AssertEx.True(near > 0.1f && far < 0.145f, $"the {side} loop is round the thigh's line ({near:0.000} to {far:0.000} m from it)");
		}

		// The waist belt is the fit's belt (HoistBandFit.Waist): widest at its half-width, deepest at its half-depth.
		float[] belt = Floats(Part(seat, "Belt").GetProperty("mesh").GetProperty("positions"));
		HoistBelt waist = HoistBandFit.Waist;
		float wide = 0f;
		float front = 0f;
		for (int i = 0; i < belt.Length; i += 3)
		{
			wide = Math.Max(wide, MathF.Abs(belt[i]));
			front = Math.Max(front, belt[i + 2] - waist.CentreZ);
		}

		AssertEx.True(wide > waist.HalfWidth && wide < waist.HalfWidth + 0.05f, $"the belt's sides ({wide:0.000} m)");
		AssertEx.True(front > waist.HalfDepth && front < waist.HalfDepth + 0.05f, $"the belt's front ({front:0.000} m)");
	}

	[RegressionTest]
	private static void TheHoistUnitHangsTheCableFromItsExitAndItsBoomReachesTheCabinRoof()
	{
		using JsonDocument payload = Load();
		JsonElement boom = payload.RootElement.GetProperty("assets").GetProperty("Boom");
		AssertNear(Vector3.Zero, Anchor(boom, "CableExit"), Mm, "the cable leaves at the unit's origin");
		Vector3 root = Anchor(boom, "BoomRoot");
		AssertEx.Near(HoistPolicy.BoomRootRight - HoistPolicy.PulleyRight, root.X, 0.002f, "the boom reaches in to where the old boom was fixed");
		AssertEx.True(root.Y > 0f && MathF.Abs(root.Z) < 0.001f, "the boom is above the exit, across the aircraft");
		// Out at the cable (the mount plate and brace go lower, at the cabin wall), nothing hangs below the exit.
		float[] positions = Floats(Part(boom, "Body").GetProperty("mesh").GetProperty("positions"));
		float lowest = float.MaxValue;
		for (int i = 0; i < positions.Length; i += 3)
		{
			if (positions[i] > -0.4f)
			{
				lowest = Math.Min(lowest, positions[i + 1]);
			}
		}

		AssertEx.True(lowest > -0.01f, $"nothing of the unit hangs below the cable's exit near the cable ({lowest:0.000} m)");
	}

	[RegressionTest]
	private static void CargoRigHasMovingPartsAndSideAnchors()
	{
		using var payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath, "hoist_cargo.json")));
		var box = payload.RootElement.GetProperty("assets").GetProperty("Cargo");
		Vector3 hinge = new(0, CargoCradle.HingeHeight, CargoCradle.HingeDepth);
		AssertNear(hinge, Position(Part(box, "Lid")), Mm, "case hinge");
		AssertNear(hinge, Position(Part(box, "Cap")), Mm, "rails swing with the lid");
		AssertNear(Vector3.Zero, Position(Part(box, "Carrier")), Mm, "runner datum");
		AssertEx.Near(-.364f, Position(Part(box, "CatchLeft")).X, Mm);
		AssertEx.Near(.364f, Position(Part(box, "CatchRight")).X, Mm);
		var web = Part(box, "Webbing");
		AssertNear(Vector3.Zero, Position(web), Mm, "strap origin");
		float[] ys = Floats(web.GetProperty("mesh").GetProperty("positions")).Where((_, i) => i % 3 == 1).ToArray();
		AssertEx.Near(0f, ys.Min(), Mm, "lower strap eye");
		AssertEx.Near(1f, ys.Max(), Mm, "upper strap eye");
		AssertEx.True(ys.Distinct().Count() >= 25, "enough rows for the bend");
		AssertEx.Near(CargoMotion.SuspendedHeight - .234f - .261f, Position(Part(box, "Spreader")).Y, Mm);
		for (int i = 0; i < 4; i++)
		{
			Vector3 eye = Anchor(box, "Eye" + i);
			AssertEx.Near((i % 2 == 0 ? -.579f : .579f), eye.X, Mm);
			AssertEx.Near(.604f, eye.Y, Mm);
			AssertEx.Near(i < 2 ? -.263f : .263f, eye.Z, Mm);
		}
	}

	[RegressionTest]
	private static void LidAndRailsClearTheLoweredBeamThroughoutTheSwing()
	{
		using var payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath, "hoist_cargo.json")));
		var box = payload.RootElement.GetProperty("assets").GetProperty("Cargo");
		var hinge = Position(Part(box, "Lid"));
		float radius = 0f, halfWidth = 0f;
		foreach (string name in new[] { "Lid", "Cap" })
		{
			var p = Floats(Part(box, name).GetProperty("mesh").GetProperty("positions"));
			for (int i = 0; i < p.Length; i += 3)
			{
				halfWidth = Math.Max(halfWidth, Math.Abs(p[i]));
				radius = Math.Max(radius, new Vector2(p[i + 1], p[i + 2]).Length());
			}
		}
		var beam = Part(box, "Spreader");
		float[] verts = Floats(beam.GetProperty("mesh").GetProperty("positions"));
		int[] indices = beam.GetProperty("mesh").GetProperty("indices").EnumerateArray().Select(e => e.GetInt32()).ToArray();
		var offset = Position(beam) - Vector3.UnitY * CargoCradle.BeamDrop - hinge;
		// Each triangle's bounding box is conservative in the plane of swing.
		// A long face may cross the lid even with all its vertices outboard.
		float clearance = float.PositiveInfinity;
		for (int i = 0; i < indices.Length; i += 3)
		{
			Vector3 a = At(verts, indices[i]) + offset;
			Vector3 b = At(verts, indices[i + 1]) + offset;
			Vector3 c = At(verts, indices[i + 2]) + offset;
			Vector3 min = Vector3.Min(a, Vector3.Min(b, c));
			Vector3 max = Vector3.Max(a, Vector3.Max(b, c));
			if (min.X > halfWidth + .01f || max.X < -halfWidth - .01f) continue;
			Vector3 nearest = Vector3.Clamp(Vector3.Zero, min, max);
			clearance = Math.Min(clearance, new Vector2(nearest.Y, nearest.Z).Length() - radius);
		}
		AssertEx.True(float.IsFinite(clearance) && clearance > .01f,
			$"swept lid needs 10 mm of clearance, has {1000f * clearance:F1} mm");
	}

	[RegressionTest]
	private static void EveryShippedHoistFileIsInThePackageAndTheInstall()
	{
		string[] shipped = Directory.GetFiles(FolderPath).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()!;
		AssertEx.Equal(25, shipped.Length, "the three hoist payloads, seven texture sets and the harness delivery animation");
		using JsonDocument allowlist = JsonDocument.Parse(File.ReadAllText(Path.Combine(PilotPolicyTestFixture.RepositoryRoot, "tools", "package-layout.allowlist.json")));
		string[] listed = allowlist.RootElement.GetProperty("mirrors").EnumerateArray()
			.Where(m => m.GetProperty("source").GetString() == "project/SamSWAT.FireSupport/CopyToOutput")
			.SelectMany(m => m.GetProperty("files").EnumerateArray().Select(f => f.GetString()!))
			.Where(f => f.StartsWith("assets/content/hoist/", StringComparison.Ordinal))
			.Select(f => f["assets/content/hoist/".Length..]).OrderBy(n => n, StringComparer.Ordinal).ToArray();
		AssertEx.SequenceEqual(shipped!, listed, "the release package lists every hoist file, and no other");
	}

	private static string FolderPath => Path.Combine(PilotPolicyTestFixture.RepositoryRoot, Folder);

	private static JsonDocument Load() => JsonDocument.Parse(File.ReadAllText(Path.Combine(FolderPath, "hoist_props.json")));

	private static JsonElement Part(JsonElement asset, string name)
	{
		foreach (JsonElement part in asset.GetProperty("parts").EnumerateArray())
		{
			if (part.GetProperty("name").GetString() == name)
			{
				return part;
			}
		}

		throw new RegressionAssertionException($"{asset.GetProperty("name").GetString()} has no part {name}");
	}

	private static Vector3 Anchor(JsonElement asset, string name)
	{
		AssertEx.True(asset.GetProperty("anchors").TryGetProperty(name, out JsonElement anchor), $"anchor {name}");
		float[] p = Floats(anchor.GetProperty("position"));
		return new Vector3(p[0], p[1], p[2]);
	}

	private static Vector3 Position(JsonElement part)
	{
		float[] p = Floats(part.GetProperty("position"));
		return new Vector3(p[0], p[1], p[2]);
	}

	private static Quaternion Rotation(JsonElement part)
	{
		float[] q = Floats(part.GetProperty("rotation"));
		return new Quaternion(q[0], q[1], q[2], q[3]);
	}

	private static float MaxZ(JsonElement part) => Floats(part.GetProperty("mesh").GetProperty("positions")).Where((_, i) => i % 3 == 2).Max();

	private static float MinZ(JsonElement part) => Floats(part.GetProperty("mesh").GetProperty("positions")).Where((_, i) => i % 3 == 2).Min();

	private static float[] Floats(JsonElement array) => array.EnumerateArray().Select(e => e.GetSingle()).ToArray();

	private static Vector3 At(float[] values, int index) => new(values[3 * index], values[3 * index + 1], values[3 * index + 2]);

	private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance, string message) =>
		AssertEx.True(Vector3.Distance(expected, actual) <= tolerance, $"{message}: expected {expected}, got {actual}");
}
