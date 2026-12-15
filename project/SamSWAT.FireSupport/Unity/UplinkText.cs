using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Use the existing Text bindings, transforms, fade groups and pointer handlers.
// The static atlas keeps live prices, countdowns and configured keys in the same
// type as the rest of the phone without registering a font in Windows.
public sealed class UplinkText : Text
{
	private static Texture2D s_sheet;
	private static UplinkTypeMetrics s_metrics;
	private static bool s_failed;
	private readonly List<UplinkTypeMetrics.Line> _lines = new(3);
	private UplinkFace _face;
	private float _tracking;
	private bool _useSheet;

	internal static bool Prepare()
	{
		if (s_sheet != null) return true;
		if (s_failed) return false;
		Texture2D sheet = null;
		try
		{
			var ui = FireSupportPlugin.Content.Ui;
			using var metrics = ui.Open("type.bin");
			s_metrics = new UplinkTypeMetrics(metrics);
			sheet = new Texture2D(2, 2, TextureFormat.RGBA32, true);
			if (!sheet.LoadImage(ui.Bytes("type.png"), false) || sheet.width != s_metrics.Width || sheet.height != s_metrics.Height)
				throw new InvalidDataException("Uplink lettering texture does not match the metrics.");
			sheet.name = "TSC Uplink lettering";
			sheet.filterMode = FilterMode.Trilinear;
			sheet.wrapMode = TextureWrapMode.Clamp;
			sheet.hideFlags = HideFlags.HideAndDontSave;
			sheet.Apply(true, true);
			s_sheet = sheet;
			return true;
		}
		catch (Exception ex)
		{
			if (sheet != null) Destroy(sheet);
			s_failed = true;
			FireSupportPlugin.LogSource.LogWarning($"Uplink using Unity fallback text: {ex.Message}");
			return false;
		}
	}

	internal void SetFace(UplinkFace face, float tracking)
	{
		_face = face;
		_tracking = tracking;
		UseSupportedFont();
		SetVerticesDirty();
	}

	public override string text
	{
		get => base.text;
		set
		{
			base.text = value;
			UseSupportedFont();
		}
	}

	private void UseSupportedFont()
	{
		// For a label with non-Latin content let Unity shape the entire string.
		bool supported = s_sheet != null && s_metrics.Supports(_face, base.text);
		if (_useSheet == supported) return;
		_useSheet = supported;
		SetMaterialDirty();
	}

	public override Texture mainTexture => _useSheet && s_sheet != null ? s_sheet : base.mainTexture;

	protected override void OnPopulateMesh(VertexHelper mesh)
	{
		if (!_useSheet || s_sheet == null)
		{
			base.OnPopulateMesh(mesh);
			return;
		}

		mesh.Clear();
		string value = base.text;
		if (string.IsNullOrEmpty(value)) return;
		var bounds = rectTransform.rect;
		float scale = s_metrics.Fit(value, _face, fontSize, bounds.width, bounds.height, _tracking, _lines);
		float size = scale * s_metrics.Em;
		float leading = size * 1.14f;
		float baseline = bounds.center.y + (_lines.Count - 1) * leading * .5f - size * .36f;
		Color32 tint = color;
		foreach (var line in _lines)
		{
			float x = alignment switch
			{
				TextAnchor.MiddleCenter => bounds.center.x - line.Width * .5f,
				TextAnchor.MiddleRight => bounds.xMax - line.Width,
				_ => bounds.xMin
			};
			char last = '\0';
			for (int i = line.Start; i < line.End; i++)
			{
				char c = value[i];
				var glyph = s_metrics.Get(_face, c);
				x += s_metrics.Adjust(_face, last, c, _tracking) * scale;
				if (glyph.Width != 0)
				{
					float left = x + glyph.Left * scale, right = left + glyph.Width * scale;
					float top = baseline + glyph.Top * scale, bottom = top - glyph.Height * scale;
					float u = glyph.X / (float)s_metrics.Width, u2 = (glyph.X + glyph.Width) / (float)s_metrics.Width;
					float v = 1f - glyph.Y / (float)s_metrics.Height, v2 = 1f - (glyph.Y + glyph.Height) / (float)s_metrics.Height;
					int start = mesh.currentVertCount;
					mesh.AddVert(new Vector3(left, bottom), tint, new Vector2(u, v2));
					mesh.AddVert(new Vector3(left, top), tint, new Vector2(u, v));
					mesh.AddVert(new Vector3(right, top), tint, new Vector2(u2, v));
					mesh.AddVert(new Vector3(right, bottom), tint, new Vector2(u2, v2));
					mesh.AddTriangle(start, start + 1, start + 2);
					mesh.AddTriangle(start, start + 2, start + 3);
				}
				x += glyph.Advance * scale;
				last = c;
			}
			baseline -= leading;
		}
	}
}
