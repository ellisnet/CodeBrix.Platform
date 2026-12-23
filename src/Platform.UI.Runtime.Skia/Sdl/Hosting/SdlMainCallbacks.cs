using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// SDL's four main callbacks. They only forward to the running <see cref="SdlHost"/>, whose methods let no exception
/// out: one that crossed an unmanaged boundary would end the process.
/// </summary>
internal static unsafe class SdlMainCallbacks
{
	private static SdlHost? _host;

	/// <summary>Runs SDL's main loop on the calling thread until the host says the application is over.</summary>
	/// <param name="host">The host.</param>
	internal static void Run(SdlHost host)
	{
		_host = host;
		try
		{
			_ = SDL_EnterAppMainCallbacks(0, null, &AppInit, &AppIterate, &AppEvent, &AppQuit);
		}
		finally
		{
			_host = null;
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static SDL_AppResult AppInit(IntPtr* appstate, int argc, byte** argv)
		=> _host!.OnAppInit();

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static SDL_AppResult AppIterate(IntPtr appstate)
		=> _host!.OnAppIterate();

	// May run on another thread, for an event that was pushed from there.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static SDL_AppResult AppEvent(IntPtr appstate, SDL_Event* e)
		=> _host!.OnAppEvent(e);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void AppQuit(IntPtr appstate, SDL_AppResult result)
		=> _host!.OnAppQuit();
}
