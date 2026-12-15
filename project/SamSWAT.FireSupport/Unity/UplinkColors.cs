namespace SamSWAT.FireSupport.ArysReloaded.Unity;

// Keep the first entry and the fallback identical for new installs and unknown values.
internal enum UplinkScreenStyle
{
	Graphite,
	SteelBlue,
	FieldGreen,
	SignalRed,
	Slate,
	Monochrome
}

// Packed sRGB values keep these choices independent of the Unity color space.
// All menu screens, including transient payment states, use the same snapshot.
internal readonly struct UplinkColors
{
	internal readonly string Backdrop;
	internal readonly int Accent, Ink, Muted, Signal, Background, Selection, Divider, Panel;

	private UplinkColors(string backdrop, int accent, int ink, int muted, int signal,
		int background, int selection, int divider, int panel)
	{
		Backdrop = backdrop;
		Accent = accent;
		Ink = ink;
		Muted = muted;
		Signal = signal;
		Background = background;
		Selection = selection;
		Divider = divider;
		Panel = panel;
	}

	internal static UplinkColors For(UplinkScreenStyle style) => style switch
	{
		// Accent, text, secondary text, signal, background, selected row, divider and panel.
		UplinkScreenStyle.SteelBlue  => new("steel_blue",  0x89C5F4, 0xE7EEF5, 0xA5B5C3, 0x88B1D4, 0x091017, 0x1D374D, 0x2B4051, 0x151F29),
		UplinkScreenStyle.FieldGreen => new("field_green", 0xB0D397, 0xE6ECE2, 0xA9B6A5, 0xA5C59E, 0x0B100E, 0x283C2D, 0x33473B, 0x19231D),
		UplinkScreenStyle.SignalRed  => new("signal_red",  0xFF7584, 0xF2F1F2, 0xB9B4B9, 0xD2C6CB, 0x0F0E11, 0x3D202A, 0x44353C, 0x201B20),
		UplinkScreenStyle.Slate      => new("slate",       0xC3B78F, 0xE1E0D4, 0xA0AAA7, 0x8EAFB9, 0x0B0F12, 0x243740, 0x384246, 0x161D21),
		UplinkScreenStyle.Monochrome => new("silver",      0xF3F4F4, 0xF3F4F4, 0xBAC0C3, 0xD7DCDE, 0x0D0E10, 0x25272B, 0x3A3C3E, 0x1E2023),
		_                            => new("graphite",    0xE3E6E8, 0xF1F2F3, 0xA6ADB3, 0xB7C2CA, 0x0D0F11, 0x34393E, 0x353A3E, 0x1B1E22),
	};
}
