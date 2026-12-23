#nullable enable

using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.TestHeads;

/// <summary>
/// Offers a <see cref="TestGraphiteHead"/> as the GPU device of the harness's window, for the UIReqs scenarios about
/// add-ins that draw on the head's device. The harness runs on the Emulated frame-buffer head, which draws in software and
/// registers no such device.
/// </summary>
/// <remarks>
/// The window itself stays a software one, so it cannot show a picture that lives on this device: those scenarios read it
/// through the add-in's own capture. The device lives for the rest of the run - a window frame recorded in a scenario may
/// still hold a picture of it after the scenario ends.
/// </remarks>
internal static class OfferedGraphiteHead
{
	private static readonly object Gate = new();

	private static bool _registered;
	private static TestGraphiteHead? _head;
	private static volatile IHeadGraphiteDevice? _offered;

	/// <summary>
	/// Registers (once per process) the window's device builder: it answers the device a scenario offered, and none
	/// otherwise - what a head that draws in software answers. Then finds out whether this machine can make one.
	/// </summary>
	/// <param name="reason">Why there is no device, or null.</param>
	/// <returns>True when scenarios can offer a device.</returns>
	internal static bool Prepare(out string? reason)
	{
		lock (Gate)
		{
			if (!_registered)
			{
				ApiExtensibility.Register<XamlRoot>(typeof(IHeadGraphiteDevice), _ => _offered!);
				_registered = true;
			}

			reason = null;
			_head ??= TestGraphiteHead.TryCreate(out reason);
			return _head is not null;
		}
	}

	/// <summary>Offers the device to every window that asks from now on.</summary>
	internal static void Offer() => _offered = _head;

	/// <summary>Makes the offered device unavailable, as a head reports one it has lost.</summary>
	internal static void Lose() => _head!.Available = false;

	/// <summary>Stops offering it; the next scenario finds it whole again.</summary>
	internal static void Withdraw()
	{
		_offered = null;
		if (_head is { } head)
		{
			head.Available = true;
		}
	}
}
