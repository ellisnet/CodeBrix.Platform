#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.HarfBuzz;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.UI;
using CodeBrix.Platform.UI.Dispatching;
using Buffer = CodeBrix.GraphicsCore.HarfBuzz.Buffer;
using GlyphInfo = Microsoft.UI.Xaml.Documents.TextFormatting.GlyphInfo;

using SegmentInfo = (int LeadingSpaces, int TrailingSpaces, int LineBreakLength, CodeBrix.GraphicsCore.Skia.GfxTypeface? Typeface, Microsoft.UI.Xaml.Documents.TextFormatting.FontDetails? FallbackFont, int NextStartingIndex);

namespace Microsoft.UI.Xaml.Documents.TextFormatting;

/// <summary>
/// The text engine's shaping of a <see cref="Run"/> into <see cref="Segment"/>s. The segments are cached in the run's
/// opaque <see cref="Run.PlatformSegments"/> slot, which the run clears when its text or a font property changes.
/// </summary>
/// <remarks>This is the engine code that lived in <c>Run.skia.cs</c>, moved verbatim (instance members are now
/// reached through the run).</remarks>
internal static class RunTextEngineExtensions
{
	/// <summary>
	/// Returns the shaped segments of <paramref name="run"/>, creating them on first use.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <returns>The segments.</returns>
	internal static IReadOnlyList<Segment> GetSegments(this Run run)
	{
		if (run.PlatformSegments is null)
		{
			run.PlatformSegments = CreateSegments(run);
		}

		Debug.Assert(run.PlatformSegments is List<Segment>);
		return Unsafe.As<List<Segment>>(run.PlatformSegments);
	}

	private static (int CodePoint, int Length) GetCodePoint(ReadOnlySpan<char> text, int i)
	{
		if (i + 1 < text.Length &&
			char.IsSurrogate(text[i]) &&
			char.IsSurrogatePair(text[i], text[i + 1]))
		{
			var codepoint = (int)((text[i] - 0xD800) * 0x400 + (text[i + 1] - 0xDC00) + 0x10000);
			return (codepoint, 2);
		}

		return (text[i], 1);
	}

	private static SegmentInfo GetSegmentStartingFrom(Run run, int i, ReadOnlySpan<char> text)
	{
		var skFont = run.GetFontInfo().GfxFont;

		var defaultTypeface = skFont.Typeface;

		if (i < text.Length && text[i] == '\t')
		{
			return (LeadingSpaces: 0, TrailingSpaces: 0, LineBreakLength: 0, Typeface: defaultTypeface, FallbackFont: null, NextStartingIndex: i + 1);
		}

		int leadingSpaces = 0;
		int trailingSpaces = 0;
		int lineBreakLength = 0;
		GfxTypeface? segmentTypeface = null;
		// The font the missing-character lookup chose for this segment, when it is not the run's own: kept so the
		// segment is shaped with exactly that font rather than with one looked up again by family name (which cannot
		// find a font the application loaded from its package, such as the symbols font).
		FontDetails? segmentFallbackFont = null;

		// Count leading spaces
		while (i < text.Length && char.IsWhiteSpace(text[i]) && !Unicode.IsLineBreak(text[i]) && text[i] != '\t')
		{
			leadingSpaces++;

			// The leading spaces should use the originally specified font.
			// This is very important for two scenarios:
			// 1. A fallback font that may be calculated later in this method may have different AdvanceX value for space character
			// 2. The specified font could actually contain actual drawing for the space character. This is extremely uncommon and is currently
			//    not supported by the drawing logic, where we just advance x-coordinate to emulate space characters.
			segmentTypeface = defaultTypeface;

			i++;
		}

		// Keep the segment going until we hit a word break opportunity or a line break
		while (i < text.Length)
		{
			if (ProcessLineBreak(text, ref i, ref lineBreakLength))
			{
				break;
			}

			// Since tabs require special handling, we put tabs in separate segments.
			// Also, we don't consider tabs "spaces" since they don't get the general space treatment.
			if (text[i] == '\t')
			{
				return (leadingSpaces, trailingSpaces, lineBreakLength, segmentTypeface, segmentFallbackFont, i);
			}

			if (Unicode.HasWordBreakOpportunityAfter(text, i) || (i + 1 < text.Length && Unicode.HasWordBreakOpportunityBefore(text, i + 1)))
			{
				if (char.IsWhiteSpace(text[i]))
				{
					if (segmentTypeface is not null && segmentTypeface != defaultTypeface)
					{
						// Don't include the trailing space in the current segment if it doesn't use the originally specified font.
						// The reasons are the same as explained for leading spaces in the beginning of this method.
						break;
					}

					trailingSpaces++;
				}

				i++;
				break;
			}

			var (codepoint, codepointLength) = GetCodePoint(text, i);

			GfxTypeface? currentTypeface;
			FontDetails? currentFallbackFont = null;
			if (skFont.ContainsGlyph(codepoint))
			{
				currentTypeface = defaultTypeface;
			}
			else
			{
				// The text engine's one missing-character lookup, shared with UnicodeText: the symbols
				// font, then the application's own fallback fonts, then - unless font isolation is on -
				// the host's fonts. Null (a control character, or a glyph nothing has) is the "not
				// found" case handled just below.
				currentFallbackFont = FontDetailsCache.GetFallbackFont(
					codepoint, (float)run.FontSize, run.FontWeight.Weight, run.FontStretch.ToEngine(), run.FontStyle.ToEngine());
				currentTypeface = currentFallbackFont?.GfxFont.Typeface;
			}

			if (currentTypeface is null)
			{
				// The requested glyph isn't found by the OS.
				if (run.Log().IsEnabled(LogLevel.Trace))
				{
					run.Log().Trace($"Failed to match codepoint '{codepoint}' (length: {codepointLength}).");
				}

				// Move over the current codepoint.
				i += codepointLength;
			}
			else if (segmentTypeface is null || currentTypeface == segmentTypeface)
			{
				segmentTypeface = currentTypeface;
				segmentFallbackFont ??= currentFallbackFont;
				i += codepointLength;
			}
			else
			{
				// Always break the current segment if the previous typeface and the current typeface are both non-null
				// and are different.
				break;
			}
		}

		// Tack on any trailing spaces or line breaks if this segment does not yet end in a line break
		if (lineBreakLength == 0)
		{
			while (i < text.Length)
			{
				if (ProcessLineBreak(text, ref i, ref lineBreakLength))
				{
					break;
				}

				if (char.IsWhiteSpace(text[i]) && text[i] != '\t')
				{
					if (segmentTypeface is not null && segmentTypeface != defaultTypeface)
					{
						// Don't include the trailing space in the current segment if it doesn't use the originally specified font.
						// The reasons are the same as explained for leading spaces in the beginning of this method.
						break;
					}

					trailingSpaces++;
					i++;
				}
				else
				{
					break;
				}
			}
		}

		return (leadingSpaces, trailingSpaces, lineBreakLength, segmentTypeface, segmentFallbackFont, i);
	}

	private static List<Segment> CreateSegments(Run run)
	{
		// TODO: Implement Bidi algorithm here to split segments by direction prior to doing the below processing on each directional piece.
		// TODO: Implement fallback font for international char segments

		List<Segment> segments = new();
		using CodeBrix.GraphicsCore.HarfBuzz.Buffer buffer = new();
		var fontInfo = run.GetFontInfo();
		var defaultTypeface = fontInfo.GfxFont.Typeface;
		var defaultFont = fontInfo.Font;
		var fontSize = fontInfo.GfxFontSize;

		defaultFont.GetScale(out int defaultFontScale, out _);
		float defaultTextSizeY = fontInfo.GfxFontSize / defaultFontScale;
		float defaultTextSizeX = defaultTextSizeY * fontInfo.GfxFontScaleX;

		var text = run.Text.AsSpan();
		int i = 0;

		while (i < text.Length)
		{
			var (leadingSpaces, trailingSpaces, lineBreakLength, typeface, segmentFallbackFont, nextStartingIndex) = GetSegmentStartingFrom(run, i, text);

			int length = nextStartingIndex - i;
			FontDetails? fallbackFont = null;
			Font font;
			int fontScale;
			float textSizeY;
			float textSizeX;
			if (typeface is not null && typeface != defaultTypeface)
			{
				if (segmentFallbackFont is not null)
				{
					// The font the missing-character lookup returned - the same one UnicodeText draws with.
					fallbackFont = segmentFallbackFont;
				}
				else
				{
					var (details, task) = FontDetailsCache.GetFont(typeface.FamilyName, (float)run.FontSize, run.FontWeight, run.FontStretch, run.FontStyle);
					if (task.IsCompletedSuccessfully)
					{
						fallbackFont = task.Result;
					}
					else
					{
						task.ContinueWith(_ =>
						{
							NativeDispatcher.Main.Enqueue(run.OnFontLoaded);
						});
						fallbackFont = details;
					}
				}

				font = fallbackFont.Font;
				font.GetScale(out fontScale, out _);
				textSizeY = fontSize / fontScale;
				textSizeX = textSizeY * fontInfo.GfxFontScaleX;
			}
			else
			{
				font = defaultFont;
				fontScale = defaultFontScale;
				textSizeY = defaultTextSizeY;
				textSizeX = defaultTextSizeX;
			}

			if (length > 0)
			{
				if (lineBreakLength == 2)
				{
					buffer.AddUtf16(text.Slice(i, length - 1)); // Skip second line break char so that it is considered part of the same cluster as the first
				}
				else
				{
					buffer.AddUtf16(text.Slice(i, length));
				}

				// TODO: Set the segment properties instead of using HB guessing like below.
				// - Set direction using Bidi algorithm.
				// - Set Language and Script on buffer. From HarfBuzz docs:

				// Script is crucial for choosing the proper shaping behaviour for scripts that require it (e.g. Arabic) and the which OpenType features defined
				// in the font to be applied.

				// Languages are crucial for selecting which OpenType feature to apply to the buffer which can result in applying language-specific behaviour.
				// Languages are orthogonal to the scripts, and though they are related, they are different concepts and should not be confused with each other.

				// buffer.Direction = ...
				// buffer.Language = ...
				// buffer.Script = ...

				// Guess the above properties for now before shaping:
				buffer.GuessSegmentProperties();
				var direction = buffer.Direction == Direction.LeftToRight ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
				if (direction == FlowDirection.LeftToRight &&
					segments.Count > 0 && segments[segments.Count - 1].Direction == FlowDirection.RightToLeft &&
					trailingSpaces + leadingSpaces == length)
				{
					// If the current segment consists of spaces only, it will be considered LeftToRight.
					// But if the previous segment was RightToLeft, we want the current segment to also be RTL.
					// This is quite hacky, it feels like GetRenderOrderedSegmentSpans is buggy and a real fix needs to go there.
					direction = FlowDirection.RightToLeft;
				}

				// We don't support ligatures for now since they can cause buggy behaviour in TextBox
				// where multiple chars in a TextBox are turned into a single glyph.
				//https://github.com/unoplatform/uno/issues/15528
				// https://github.com/unoplatform/uno/issues/16788
				// https://harfbuzz.github.io/shaping-opentype-features.html
				font.Shape(buffer, new Feature(new Tag('l', 'i', 'g', 'a'), 0));

				if (buffer.Direction == Direction.RightToLeft)
				{
					buffer.ReverseClusters();
				}

				var glyphs = GetGlyphs(buffer, i, textSizeX, textSizeY);

				Debug.Assert(!(run.Text.AsSpan(i, length).Contains('\t')) || length == 1);
				if (length == 1 && text[i] == '\t')
				{
					glyphs[0] = glyphs[0] with { GlyphId = _getSpaceGlyph(fontInfo.Font) };
				}

				var segment = new Segment(run, direction, i, length, leadingSpaces, trailingSpaces, lineBreakLength, glyphs, fallbackFont);

				segments.Add(segment);
				buffer.ClearContents();
			}

			i = nextStartingIndex;
		}

		return segments;

		// Local functions:

		static List<GlyphInfo> GetGlyphs(Buffer buffer, int clusterStart, float textSizeX, float textSizeY)
		{
			int length = buffer.Length;
			var hbGlyphs = buffer.GetGlyphInfoSpan();
			var hbPositions = buffer.GetGlyphPositionSpan();

			List<TextFormatting.GlyphInfo> glyphs = new(length);

			for (int i = 0; i < length; i++)
			{
				var hbGlyph = hbGlyphs[i];
				var hbPos = hbPositions[i];

				TextFormatting.GlyphInfo glyph = new(
					(ushort)hbGlyph.Codepoint,
					clusterStart + (int)hbGlyph.Cluster,
					hbPos.XAdvance * textSizeX,
					hbPos.XOffset * textSizeX,
					hbPos.YOffset * textSizeY
				);

				glyphs.Add(glyph);
			}

			return glyphs;
		}
	}

	private static bool ProcessLineBreak(ReadOnlySpan<char> text, ref int i, ref int lineBreakLength)
	{
		if (Unicode.IsLineBreak(text[i]))
		{
			if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
			{
				lineBreakLength = 2;
				i += 2;
			}
			else
			{
				lineBreakLength = 1;
				i++;
			}

			return true;
		}

		return false;
	}

	private static readonly Func<Font, ushort> _getSpaceGlyph =
		((Func<Font, ushort>?)(font =>
		{
			using var buffer = new CodeBrix.GraphicsCore.HarfBuzz.Buffer();
			buffer.AddUtf8(" ");
			buffer.GuessSegmentProperties();
			font.Shape(buffer);
			return (ushort)buffer.GlyphInfos[0].Codepoint;
		}))
		.AsMemoized();
}
