using SamSWAT.FireSupport.ArysReloaded.Integration;
using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// A small passive LCD, in tablet space. Never clone a live menu, broadcast
// a player's balance/radar, or assign a first-person camera to a remote arm.
internal static class ObservedWristDisplay
{
	private static readonly Material[] Screens = new Material[4];
	private static Mesh _glass;
	private static bool _unavailable;

	internal static GameObject Create(Transform tablet, ArmActivity mode)
	{
		if (_unavailable) return null;
		try
		{
			if (_glass == null)
			{
				var data = UplinkTabletModel.DeviceData;
				float x = data.PictureHalfWidth, y = data.PictureHalfHeight, z = -data.PictureLift - .0002f;
				_glass = new Mesh
				{
					name = "TSC observed wrist glass",
					vertices = new[] { new Vector3(-x,-y,z), new Vector3(-x,y,z), new Vector3(x,y,z), new Vector3(x,-y,z) },
					uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
					triangles = new[] { 0,1,2,0,2,3 }
				};
				_glass.RecalculateBounds();
			}
			var shader = Shader.Find("Unlit/Texture");
			if (shader == null) return null;
			int index = (int)mode;
			if (Screens[index] == null)
				Screens[index] = new Material(shader) { name = "TSC observed " + mode, mainTexture = Display(mode) };
			var go = new GameObject("TSC wrist LCD") { layer = tablet.gameObject.layer };
			go.transform.SetParent(tablet, false);
			go.AddComponent<MeshFilter>().sharedMesh = _glass;
			var r = go.AddComponent<MeshRenderer>();
			r.sharedMaterial = Screens[index];
			r.shadowCastingMode = ShadowCastingMode.Off;
			r.receiveShadows = false;
			return go;
		}
		catch (Exception ex)
		{
			_unavailable = true;
			FireSupportPlugin.LogSource?.LogWarning($"TSC wrist LCD unavailable: {ex.Message}");
			return null;
		}
	}

	private static Texture2D Display(ArmActivity mode)
	{
		const int width = 192, height = 108;
		var pixels = new Color32[width * height];
		var dark = new Color32(12, 16, 19, 255);
		var bright = new Color32(197, 206, 208, 255);
		var mid = new Color32(65, 75, 81, 255);
		var soft = new Color32(26, 32, 37, 255);
		void Rect(int x, int y, int w, int h, Color32 color)
		{
			for (int j = y; j < y + h; j++)
			for (int i = x; i < x + w; i++) pixels[j * width + i] = color;
		}
		void Art(string asset, int x, int y, int w, int h)
		{
			var ui = FireSupportPlugin.Content.Ui;
			string name = asset + ".png";
			if (!ui.Contains(name)) return;
			var image = new Texture2D(2, 2);
			try
			{
				if (!image.LoadImage(ui.Bytes(name))) return;
				for (int j = 0; j < h; j++)
				for (int i = 0; i < w; i++)
				{
					int k = (y + j) * width + x + i;
					float alpha = image.GetPixelBilinear((i + .5f) / w, (j + .5f) / h).a;
					pixels[k] = Color.Lerp(pixels[k], bright, alpha);
				}
			}
			finally { Object.Destroy(image); }
		}
		Rect(0, 0, width, height, dark);
		Art("tsc", 7, 91, 33, 13);
		Rect(7, 85, 178, 1, mid);
		for (int i = 0; i < 3; i++) Rect(60 + i * 42, 95, 30, 3, (int)mode == i + 1 ? bright : mid);
		for (int i = 0; i < 4; i++)
		{
			int y = 60 - i * 16;
			Rect(7, y, 75, 14, i == 0 ? mid : soft);
			Rect(12, y + 6, 39 - i * 3, 2, i == 0 ? bright : mid);
		}
		Art(mode == ArmActivity.Radar ? "uav_recon" : mode == ArmActivity.Deploy ? "fulton" : "extraction", 109, 30, 53, 46);
		Rect(95, 10, 85, 11, bright);
		var tex = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = "TSC remote LCD " + mode };
		tex.SetPixels32(pixels);
		tex.Apply(true, true);
		return tex;
	}
}
