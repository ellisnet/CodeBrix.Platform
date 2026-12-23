@needs-graphics3dgl @needs-egl
Feature: Graphics3DGL off-screen context
	An OffscreenGLContext hands an application a live OpenGL binding without any element: the
	application draws into a framebuffer of its own, reads the pixels back and gives the context
	back when it is done.

	Deliberately out of scope here: what is drawn (the GLCanvasElement requirements cover drawing
	with the very same binding), and which flavour of OpenGL the host hands out.

	THESE TWO SCENARIOS ARE A FENCE. A second off-screen OpenGL context in one process once ended
	the process: the panel's host gave the first one back - freeing its rendering device and closing
	its device descriptor - without ending the EGL display that was still pointing at both, and the
	next context creation walked into what was left. The host now ends its display on the way out
	(MEASURED 2026-09-10, FrameBufferNativeOpenGLWrapper.Dispose). Two contexts, one after the
	other, in one process are what provoked it.

Scenario: An off-screen OpenGL context gives back the pixels drawn in it
	When an off-screen OpenGL context clears a 32 by 16 framebuffer to "Red" and is given back
	Then the pixel read back from the off-screen OpenGL context is "Red"

Scenario: A second off-screen OpenGL context works after the first was given back
	When an off-screen OpenGL context clears a 32 by 16 framebuffer to "Red" and is given back
	And an off-screen OpenGL context clears a 16 by 16 framebuffer to "Lime" and is given back
	Then the pixel read back from the off-screen OpenGL context is "Lime"
