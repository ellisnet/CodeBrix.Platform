namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// One format of data offered to other applications. The bytes are made when somebody asks for them, and once.
/// </summary>
/// <param name="mimeType">The format's name.</param>
/// <param name="getBytes">
/// Makes the bytes. It runs while SDL answers another application, so it must work from data it already has, and never
/// reach back into the application's data package.
/// </param>
internal sealed class SdlDataEntry(string mimeType, Func<byte[]> getBytes)
{
	private readonly Lazy<byte[]> _bytes = new(getBytes);

	/// <summary>The format's name.</summary>
	internal string MimeType { get; } = mimeType;

	/// <summary>The bytes.</summary>
	internal byte[] Bytes => _bytes.Value;
}
