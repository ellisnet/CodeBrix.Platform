@needs-webgpu
Feature: WebGpuRenderView direct render path
	An application that opts in to direct GPU rendering (UseDirectGpuRenderingMode()) lets the view render on the
	head's OWN GPU device where the head shares one, and hand the head GPU-resident frames with no processor readback.
	The render path is named after the API that device runs on: DirectVulkan here. Where the head shares no device the
	view uses Readback, silently, and shows the same picture.

	The harness runs on the software frame-buffer head, which has no GPU device and cannot show a GPU image: the direct
	scenarios therefore offer, as the window's device, one on the software WebGPU adapter behind the very seam a GPU head
	registers, and read the picture through the view's own capture of the frame it draws. The window-level proof on a
	real GPU window is a live run, not a scenario.

	Those direct views are given Opacity 0, so the frame-buffer head never draws them.

	Deliberately out of scope: Metal and Direct3D 12 (other operating systems) and the exact frame rate.

@needs-head-gpu
Scenario: With direct rendering on and a head GPU device, the view renders on it
	Given the application uses direct GPU rendering
	And the window shares the head's GPU device
	And the application shows a Grid named "cell" 320 by 240
	And the layout "cell" holds a WebGpuRenderView named "view" with:
		| Property   | Value   |
		| ClearColor | #FF0000 |
		| Opacity    | 0       |
	When the DeviceReady of "view" is raised within 8000 milliseconds
	Then the RenderPath of "view" is "DirectVulkan"
	And the picture of "view" shows at least 99 percent "#FF0000" within 8000 milliseconds

@needs-head-gpu
Scenario: A triangle reaches the direct picture over the clear colour
	Given the application uses direct GPU rendering
	And the window shares the head's GPU device
	And the application shows a Grid named "cell" 320 by 240
	And the layout "cell" holds a WebGpuRenderView named "view" with:
		| Property   | Value    |
		| ClearColor | #0000FF  |
		| Renderer   | Triangle |
		| Opacity    | 0        |
	Then the RenderPath of "view" is "DirectVulkan"
	And the picture of "view" shows at least 15 percent "#00FF00" within 8000 milliseconds
	And the picture of "view" shows at least 40 percent "#0000FF" within 1000 milliseconds

@needs-head-gpu
Scenario: A direct view taken out of the tree and put back uses the head's device again
	Given the application uses direct GPU rendering
	And the window shares the head's GPU device
	And the application shows a Grid named "cell" 320 by 240
	And the layout "cell" holds a WebGpuRenderView named "view" with:
		| Property   | Value   |
		| ClearColor | #FF0000 |
		| Opacity    | 0       |
	And "view" has rendered 3 frames within 8000 milliseconds
	When "view" is taken out of its layout
	Then the DeviceLost of "view" is raised within 3000 milliseconds
	And the RenderPath of "view" is "None"
	When "view" is put back into its layout
	Then "view" has had 2 devices within 8000 milliseconds
	And the RenderPath of "view" is "DirectVulkan"
	And the picture of "view" shows at least 99 percent "#FF0000" within 8000 milliseconds

Scenario: With direct rendering on and no head device, the view falls back to Readback and shows the same picture
	Given the application uses direct GPU rendering
	And the application shows a Grid named "cell" 320 by 240
	And the layout "cell" holds a WebGpuRenderView named "view" with:
		| Property   | Value   |
		| ClearColor | #FF0000 |
	When the DeviceReady of "view" is raised within 8000 milliseconds
	Then the RenderPath of "view" is "Readback"
	And the region of "view" shows at least 99 percent "#FF0000" within 8000 milliseconds
