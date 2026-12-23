namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Hands out the pointer ids of fingers and pens: small numbers, unique in the process while they are in use, and never
/// the mouse's.
/// </summary>
internal sealed class SdlPointerIds
{
	private const uint First = SdlPointer.MousePointerId + 1;

	private readonly HashSet<uint> _used = new();

	/// <summary>The ids of this process. Windows share them, so two fingers on two windows differ.</summary>
	internal static SdlPointerIds Shared { get; } = new();

	/// <summary>Takes the smallest free id.</summary>
	/// <returns>The id.</returns>
	internal uint Take()
	{
		var id = First;
		while (!_used.Add(id))
		{
			id++;
		}

		return id;
	}

	/// <summary>Gives an id back.</summary>
	/// <param name="id">The id.</param>
	internal void Return(uint id) => _used.Remove(id);
}
