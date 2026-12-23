using CodeBrix.Platform.Extensions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;
using Windows.ApplicationModel.DataTransfer.DragDrop.Core;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Data from another application that hovers over a window, or was dropped on it.
/// </summary>
internal interface ISdlDropSession
{
	/// <summary>Moves the data.</summary>
	/// <param name="position">Where it is, in effective pixels.</param>
	/// <returns>The operation the target under it accepts.</returns>
	DataPackageOperation Move(Point position);

	/// <summary>Drops the data. The session is over.</summary>
	/// <param name="position">Where, in effective pixels.</param>
	/// <returns>The operation the target accepted; none when it refused.</returns>
	DataPackageOperation Drop(Point position);

	/// <summary>The data left the window. The session is over.</summary>
	void Abort();
}

/// <summary>
/// A drop session in the framework's drag and drop manager.
/// </summary>
internal sealed class SdlDropSession : ISdlDropSession
{
	private static uint _lastFrameId;

	private readonly CoreDragDropManager _manager;

	// A new one each time, so a session whose handlers still run is not mistaken for the next one.
	private readonly long _sourceId = Microsoft.UI.Xaml.Input.Pointer.CreateUniqueIdForUnknownPointer();

	/// <summary>Starts a session: the data came into the window.</summary>
	/// <param name="xamlRoot">The window's root.</param>
	/// <param name="data">The data.</param>
	/// <param name="position">Where it is, in effective pixels.</param>
	internal SdlDropSession(XamlRoot xamlRoot, DataPackageView data, Point position)
	{
		_manager = XamlRoot.GetCoreDragDropManager(xamlRoot);
		_manager.DragStarted(new CoreDragInfo(CreateSource(position), data, DataPackageOperation.Copy));
	}

	/// <inheritdoc />
	public DataPackageOperation Move(Point position) => _manager.ProcessMoved(CreateSource(position));

	/// <inheritdoc />
	public DataPackageOperation Drop(Point position) => _manager.ProcessDropped(CreateSource(position));

	/// <inheritdoc />
	public void Abort() => _ = _manager.ProcessAborted(_sourceId);

	private Source CreateSource(Point position) => new(_sourceId, ++_lastFrameId, position);

	private sealed class Source(long id, uint frameId, Point position) : IDragEventSource
	{
		/// <inheritdoc />
		public long Id => id;

		/// <inheritdoc />
		public uint FrameId => frameId;

		/// <inheritdoc />
		public (Point location, DragDropModifiers modifier) GetState() => (position, DragDropModifiers.None);

		/// <inheritdoc />
		public Point GetPosition(object? relativeTo) => relativeTo switch
		{
			null => position,
			UIElement element => UIElement.GetTransform(element, null).Inverse().Transform(position),
			_ => throw new InvalidOperationException("The position can only be relative to a UIElement."),
		};
	}
}
