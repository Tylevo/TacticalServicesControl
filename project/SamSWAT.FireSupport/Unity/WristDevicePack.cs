#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace SamSWAT.FireSupport.ArysReloaded.Unity;

/// <summary>Read-only, data-only companion to Core. No source textures, code or file names
/// are resolved from the pack. The same DLL is used for the standalone phone build.</summary>
internal sealed class WristDevicePack
{
	internal const string FileName = "tsc_wrist_device.tscpack";
	internal const int Length = 5694752;
	internal const string Sha256 = "A209A1EB4F433FFA89EC5B1745A4FE8D7F69817195EC48087C56EE2A5F16ED39";
	internal const int Side = 1024;
	private const int MapBytes = Side * Side * 4;
	private const int BlocksPerModel = 4;
	private readonly byte[] _bytes;
	private readonly (int offset, int compressed, int size)[] _blocks = new (int, int, int)[2 * BlocksPerModel];

	internal static string Location(string pluginDirectory) =>
		Path.Combine(pluginDirectory, "assets", "content", "ui", FileName);

	internal static WristDevicePack? Open(string pluginDirectory, out string problem) =>
		OpenFile(Location(pluginDirectory), out problem);

	internal static WristDevicePack? OpenFile(string path, out string problem)
	{
		try
		{
			using var file = File.OpenRead(path);
			if (file.Length != Length) throw new InvalidDataException("incorrect pack length");
			using var reader = new BinaryReader(file);
			var pack = new WristDevicePack(reader.ReadBytes(Length));
			problem = string.Empty;
			return pack;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
			ex is InvalidDataException || ex is CryptographicException)
		{
			problem = ex is FileNotFoundException || ex is DirectoryNotFoundException
				? "wrist device pack absent" : "wrist device pack unavailable (" + ex.Message + ")";
			return null;
		}
	}

	private WristDevicePack(byte[] bytes)
	{
		using var sha = SHA256.Create();
		if (bytes.Length != Length || BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") != Sha256)
			throw new InvalidDataException("wrist device pack version or checksum mismatch");
		_bytes = bytes;
		using var reader = new BinaryReader(new MemoryStream(bytes, writable: false));
		if (Encoding.ASCII.GetString(reader.ReadBytes(8)) != "TSCWRST1")
			throw new InvalidDataException("unknown wrist device format");
		for (int i = 0; i < _blocks.Length; ++i)
		{
			int size = reader.ReadInt32();
			int compressed = reader.ReadInt32();
			int offset = (int)reader.BaseStream.Position;
			if (size <= 0 || size > 8 * 1024 * 1024 || compressed <= 0 || compressed > bytes.Length - offset ||
			    (i % BlocksPerModel != 0 && size != MapBytes))
				throw new InvalidDataException("invalid wrist device block");
			_blocks[i] = (offset, compressed, size);
			reader.BaseStream.Position += compressed;
		}
		if (reader.BaseStream.Position != bytes.Length) throw new InvalidDataException("unexpected wrist data");
	}

	internal byte[] Mesh(bool straps) => Read(straps ? BlocksPerModel : 0);

	// RGBA32, bottom row first. Surface + gloss, packed normal, specular.
	internal byte[] Map(bool straps, int channel)
	{
		if ((uint)channel >= 3u) throw new ArgumentOutOfRangeException(nameof(channel));
		return Read((straps ? BlocksPerModel : 0) + 1 + channel);
	}

	private byte[] Read(int index)
	{
		var block = _blocks[index];
		using var input = new MemoryStream(_bytes, block.offset, block.compressed, writable: false);
		using var inflate = new DeflateStream(input, CompressionMode.Decompress);
		var result = new byte[block.size];
		int offset = 0;
		while (offset < result.Length)
		{
			int count = inflate.Read(result, offset, result.Length - offset);
			if (count == 0) throw new InvalidDataException("incomplete wrist data");
			offset += count;
		}
		if (inflate.ReadByte() != -1) throw new InvalidDataException("oversized wrist data");
		return result;
	}
}
