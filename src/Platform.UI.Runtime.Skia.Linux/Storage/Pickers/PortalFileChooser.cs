using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.LinuxDBus;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Shows the file dialogs of the desktop portal, over D-Bus. The same on X11 and Wayland.
/// </summary>
/// <remarks>
/// Version 3 of the portal is needed; version 4 is compatible with it. Without a session bus or a portal there is no
/// dialog: that is an Error line and an empty answer.
/// </remarks>
internal static class PortalFileChooser
{
	private const string Service = "org.freedesktop.portal.Desktop";
	private const string DesktopPath = "/org/freedesktop/portal/desktop";
	private const string ChooserInterface = "org.freedesktop.portal.FileChooser";
	private const string RequestInterface = "org.freedesktop.portal.Request";
	private const string PropertiesInterface = "org.freedesktop.DBus.Properties";
	private const uint MinimumVersion = 3;

	private static readonly TimeSpan _connectTimeout = TimeSpan.FromSeconds(1);

	// The answers of org.freedesktop.portal.Request.
	private const uint ResponseSuccess = 0;
	private const uint ResponseCancelled = 1;

	/// <summary>Shows a dialog and waits for the user.</summary>
	/// <param name="request">What to ask for.</param>
	/// <param name="parentWindow">The window the dialog belongs to, in the portal's notation; empty for none.</param>
	/// <param name="token">Closes the dialog.</param>
	/// <returns>The paths the user chose. Empty when the dialog was closed or could not be shown.</returns>
	internal static async Task<IReadOnlyList<string>> ShowAsync(PortalFileChooserRequest request, string parentWindow, CancellationToken token)
	{
		var log = typeof(PortalFileChooser);
		if (token.IsCancellationRequested)
		{
			return [];
		}

		if (DBusAddress.Session is not { } address)
		{
			log.LogError()?.Error("A file picker needs the desktop portal, and there is no D-Bus session bus.");
			return [];
		}

		try
		{
			using var connection = new DBusConnection(address);
			var connect = connection.ConnectAsync().AsTask();
			if (await Task.WhenAny(connect, Task.Delay(_connectTimeout, token)) != connect)
			{
				if (!token.IsCancellationRequested)
				{
					log.LogError()?.Error("Timed out while connecting to the D-Bus session bus for a file picker.");
				}

				return [];
			}

			await connect;

			var version = await connection.CallMethodAsync(CreateGetVersion(connection), static (message, _) => ReadVersion(message));
			if (version < MinimumVersion)
			{
				log.LogError()?.Error($"File pickers need version {MinimumVersion} of the desktop portal's file chooser, and this is version {version}.");
				return [];
			}

			var handleToken = $"CodeBrixFileChooser{Random.Shared.NextInt64()}";
			var requestPath = $"{DesktopPath}/request/{connection.UniqueName![1..].Replace('.', '_')}/{handleToken}";
			var answer = new TaskCompletionSource<(uint Response, string[] Uris)>(TaskCreationOptions.RunContinuationsAsynchronously);

			// Before the request is sent, or a fast answer would be missed.
			using var watch = await connection.WatchSignalAsync(
				Service,
				requestPath,
				RequestInterface,
				"Response",
				static (message, _) => ReadResponse(message),
				(Notification<(uint Response, string[] Uris)> notification) =>
				{
					if (notification.HasValue)
					{
						answer.TrySetResult(notification.Value);
					}
					else
					{
						answer.TrySetException(notification.CompletionReason ?? new InvalidOperationException("The portal's answer got lost."));
					}
				},
				ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnConnectionFailed | ObserverFlags.EmitOnReaderFailed,
				emitOnCapturedContext: false);

			log.LogDebug()?.Debug($"{request.Method} of the desktop portal (version {version}) for parent window '{parentWindow}'.");

			var actualPath = await connection.CallMethodAsync(
				CreateShow(connection, request, parentWindow, handleToken),
				static (message, _) => message.GetBodyReader().ReadObjectPathAsString());
			if (actualPath != requestPath)
			{
				log.LogError()?.Error($"The desktop portal answers at '{actualPath}' instead of '{requestPath}'.");
				return [];
			}

			uint response;
			string[] uris;
			try
			{
				(response, uris) = await answer.Task.WaitAsync(token);
			}
			catch (OperationCanceledException)
			{
				// The portal says nothing more about a request that its caller closed.
				await connection.CallMethodAsync(CreateClose(connection, requestPath));
				return [];
			}

			switch (response)
			{
				case ResponseSuccess:
					return PortalFileChooserRequest.ToPaths(uris);
				case ResponseCancelled:
					return [];
				default:
					log.LogError()?.Error($"The file dialog ended without an answer (response {response}).");
					return [];
			}
		}
		catch (Exception e)
		{
			log.LogError()?.Error("The desktop portal could not show a file dialog.", e);
			return [];
		}
	}

	private static MessageBuffer CreateGetVersion(DBusConnection connection)
	{
		using var writer = connection.GetMessageWriter();
		writer.WriteMethodCallHeader(Service, DesktopPath, PropertiesInterface, "Get", "ss");
		writer.WriteString(ChooserInterface);
		writer.WriteString("version");
		return writer.CreateMessage();
	}

	private static MessageBuffer CreateShow(DBusConnection connection, PortalFileChooserRequest request, string parentWindow, string handleToken)
	{
		using var writer = connection.GetMessageWriter();
		writer.WriteMethodCallHeader(Service, DesktopPath, ChooserInterface, request.Method, "ssa{sv}");
		writer.WriteString(parentWindow);
		writer.WriteString(request.Title);
		writer.WriteDictionary(request.ToOptions(handleToken));
		return writer.CreateMessage();
	}

	private static MessageBuffer CreateClose(DBusConnection connection, string requestPath)
	{
		using var writer = connection.GetMessageWriter();
		writer.WriteMethodCallHeader(Service, requestPath, RequestInterface, "Close");
		return writer.CreateMessage();
	}

	private static uint ReadVersion(Message message)
	{
		var reader = message.GetBodyReader();
		return reader.ReadVariantValue().GetUInt32();
	}

	private static (uint Response, string[] Uris) ReadResponse(Message message)
	{
		var reader = message.GetBodyReader();
		var response = reader.ReadUInt32();
		var results = reader.ReadDictionaryOfStringToVariantValue();
		return (response, results.TryGetValue("uris", out var uris) ? uris.GetArray<string>() : []);
	}
}
