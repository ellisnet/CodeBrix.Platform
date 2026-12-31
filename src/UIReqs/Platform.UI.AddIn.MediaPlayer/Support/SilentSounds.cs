using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CodeBrix.Platform.UI.AddIn.MediaPlayer.UIReqs.Support;

/// <summary>
/// Sounds of digital silence, written when a scenario asks for them. No two of a playlist are equally long, so the length a
/// player reports says which of them it is playing.
/// </summary>
public sealed class SilentSounds : IDisposable
{
	private const int SampleRate = 8000;

	private readonly string _folder = Directory.CreateTempSubdirectory("CodeBrix.SilentSounds-").FullName;

	/// <summary>The address of a file that is not there.</summary>
	public Uri Missing => new(Path.Combine(_folder, "missing.wav"));

	/// <summary>Writes a sound, unless it is there already.</summary>
	/// <param name="milliseconds">How long it is.</param>
	/// <returns>Its address.</returns>
	public Uri Of(int milliseconds)
	{
		var path = Path.Combine(_folder, $"{milliseconds}.wav");
		if (!File.Exists(path))
		{
			// 16 bits, one channel.
			var length = SampleRate * milliseconds / 1000 * 2;
			using var writer = new BinaryWriter(File.Create(path));
			writer.Write(Encoding.ASCII.GetBytes("RIFF"));
			writer.Write(36 + length);
			writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
			writer.Write(16);
			writer.Write((short)1);
			writer.Write((short)1);
			writer.Write(SampleRate);
			writer.Write(SampleRate * 2);
			writer.Write((short)2);
			writer.Write((short)16);
			writer.Write(Encoding.ASCII.GetBytes("data"));
			writer.Write(length);
			writer.Write(new byte[length]);
		}

		return new Uri(path);
	}

	/// <inheritdoc />
	public void Dispose() => Directory.Delete(_folder, recursive: true);
}
