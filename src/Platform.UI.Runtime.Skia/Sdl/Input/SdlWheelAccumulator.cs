namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Turns fractional amounts into whole numbers without losing the rest: what an amount leaves over is added to the next.
/// </summary>
internal struct SdlWheelAccumulator
{
	private double _remainder;

	/// <summary>Adds an amount.</summary>
	/// <param name="amount">The amount.</param>
	/// <returns>The whole part to report now; 0 when there is nothing to report yet.</returns>
	internal int Add(double amount)
	{
		if (!double.IsFinite(amount))
		{
			return 0;
		}

		var total = _remainder + amount;
		var whole = Math.Round(total);
		_remainder = total - whole;
		return (int)whole;
	}

	/// <summary>Forgets what was left over.</summary>
	internal void Reset() => _remainder = 0;
}
