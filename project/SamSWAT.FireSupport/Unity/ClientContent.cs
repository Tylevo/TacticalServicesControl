#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Independent, lazy media caches. No open files or shared stream cursors during gameplay.</summary>
internal sealed class ClientContent
{
	// Preserve existing sprite cache keys for packed artwork and loose overlays.
	internal const string UiPrefix = "TSC.UplinkUI.";
	internal ClientAssetPack Ui { get; }
	internal ClientAssetPack Harness { get; }
	internal ClientAssetPack Recon { get; }

	internal ClientContent(string pluginDirectory)
	{
		string root = Path.Combine(pluginDirectory, "assets", "content");
		Ui = new ClientAssetPack(Path.Combine(root, "ui", "tsc_ui.tscdata"),
			"2221E0FB08F64E56DFEAE6516B7473E2B4E6B1ECBF509D6BFDBC4A97865EBA6C");
		Harness = new ClientAssetPack(Path.Combine(root, "audio", "tsc_harness.tscdata"),
			"5ECC45DF3917628AB67132A00D2CA68FA6B498C401C795757728F552D10F3401");
		Recon = new ClientAssetPack(Path.Combine(root, "vehicles", "tsc_recon.tscdata"),
			"A7523FD93FF4CA40F3521CA15C95AC2063E2FE520944AD0275220CA923CC9217");
	}
}

internal sealed class ClientAssetPack
{
	private readonly Lazy<Dictionary<string, byte[]>> _files;

	internal ClientAssetPack(string path, string sha256) =>
		_files = new Lazy<Dictionary<string, byte[]>>(() => Load(path, sha256));

	internal bool Contains(string name) => _files.Value.ContainsKey(name);

	internal MemoryStream Open(string name) =>
		_files.Value.TryGetValue(name, out var bytes)
			? new MemoryStream(bytes, writable: false)
			: throw new FileNotFoundException("Missing TSC media", name);

	// Give Unity its own buffer without exposing the cache to mutation.
	internal byte[] Bytes(string name)
	{
		using var stream = Open(name);
		return stream.ToArray();
	}

	private static Dictionary<string, byte[]> Load(string path, string sha256)
	{
		using var file = File.OpenRead(path);
		if (file.Length == 0 || file.Length > 8 * 1024 * 1024)
			throw new InvalidDataException("Invalid TSC pack length: " + path);
		using var sha = SHA256.Create();
		if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") != sha256)
			throw new InvalidDataException("TSC pack checksum mismatch: " + path);
		file.Position = 0;
		using var archive = new ZipArchive(file, ZipArchiveMode.Read);
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (var entry in archive.Entries)
		{
			// Packed entries are flat, stored verbatim and never extracted to disk.
			if (entry.FullName != entry.Name || entry.Name.Length == 0 || files.ContainsKey(entry.Name) ||
				entry.Length <= 0 || entry.Length != entry.CompressedLength || entry.Length > file.Length)
				throw new InvalidDataException("Invalid TSC media entry: " + entry.FullName);
			using var reader = new BinaryReader(entry.Open());
			var data = reader.ReadBytes((int)entry.Length);
			if (data.Length != entry.Length) throw new EndOfStreamException(entry.Name);
			files.Add(entry.Name, data);
		}
		return files;
	}
}
