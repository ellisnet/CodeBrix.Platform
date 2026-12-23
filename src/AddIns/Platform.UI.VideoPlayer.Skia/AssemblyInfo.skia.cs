using System.Runtime.CompilerServices;

// CodeBrix.Platform.UI.VideoPlayer.Skia (the element, the render driver and the picture surface since the Core/Skia split):
// the add-in's own test suite, as before the split.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.VideoPlayer.Tests")]

// Its UIReqs pair: the scenario in which the head loses its graphics device repaints the player's surface, as a head does.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs.Portrait")]
