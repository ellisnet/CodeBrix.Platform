@needs-svg
Feature: An SVG that is fetched from its address
	An SvgImageSource fetches the document its UriSource names. A document that cannot be fetched is
	reported once, as a network error, wherever it should have come from, and the Image stays empty.
	The source may be given to an Image or an ImageBrush while it is still loading, or to both: the
	picture appears in each of them when it has arrived.
	Deliberately out of scope: any address on another machine. The web server runs inside the test,
	and nobody listens at port 1 of this machine.

Scenario Outline: A document that cannot be fetched is reported and leaves the Image empty
	Given the application shows an SvgImage named "pic" with:
		| Property | Value |
		| Width    | 200   |
		| Height   | 200   |
		| Stretch  | Fill  |
	When the SVG of "pic" is fetched from "<uri>"
	And the frame is captured
	Then the SVG of "pic" loaded with status "NetworkError"
	And the load of "pic" raised once each, on the UI thread, "OpenFailed, ImageFailed"
	And the region of "pic" is blank

	Examples:
		| uri                                           |
		| ms-appx:///Assets/no-such-drawing.svg         |
		| file:///no/such/folder/drawing.svg            |
		| embedded://./(assembly).no-such-drawing.svg   |
		| embedded://No.Such.Assembly/Some.Resource.svg |
		| http://127.0.0.1:1/drawing.svg                |

Scenario: A handler that is attached after the source was made is told of the failure
	Given the application shows nothing
	When the application makes an SvgImageSource of "file:///no/such/folder/drawing.svg" and attaches its handlers 300 milliseconds later, in the same piece of work
	Then the source and the elements raised once each, on the UI thread, "OpenFailed"

Scenario Outline: An ImageBrush that gets the source while it loads draws the picture
	Given the application shows a Border named "panel" 200 by 100
	When "panel" gets the SVG "TwoHalves" while a web server is about to answer "<answer>"
	And the frame is captured
	Then the source and the elements raised once each, on the UI thread, "Opened, panel.ImageOpened"
	And the leftmost 90 pixels of "panel" are uniformly "Red"
	And the rightmost 90 pixels of "panel" are uniformly "Blue"

	Examples:
		| answer               |
		| 200/picture          |
		| redirect/200/picture |

Scenario Outline: An ImageBrush that gets the source while it loads is told of the failure
	Given the application shows a Border named "panel" 200 by 100
	When "panel" gets the SVG "TwoHalves" while a web server is about to answer "<answer>"
	And the frame is captured
	Then the source and the elements raised once each, on the UI thread, "OpenFailed, panel.ImageFailed"
	And the region of "panel" is blank

	Examples:
		| answer      |
		| 404/page    |
		| 404/picture |
		| no-http     |

Scenario Outline: An Image and an ImageBrush share a source that is still loading
	Given the application shows a StackPanel named "board"
	And the layout "board" holds an SvgImage named "pic" with:
		| Property | Value |
		| Width    | 200   |
		| Height   | 100   |
		| Stretch  | Fill  |
	And the layout "board" holds a Border named "panel" with:
		| Property | Value |
		| Width    | 200   |
		| Height   | 100   |
	When "pic, panel" gets the SVG "TwoHalves" while a web server is about to answer "<answer>"
	And the frame is captured
	Then the source and the elements raised once each, on the UI thread, "<events>"
	And the region of "pic" <pic>
	And the region of "panel" <panel>

	Examples:
		| answer      | events                                         | pic            | panel          |
		| 200/picture | Opened, pic.ImageOpened, panel.ImageOpened     | contains "Red" | contains "Red" |
		| 404/page    | OpenFailed, pic.ImageFailed, panel.ImageFailed | is blank       | is blank       |

Scenario: An Image that leaves the tree and comes back while its source loads draws the picture
	Given the application shows a StackPanel named "board"
	And the layout "board" holds an SvgImage named "pic" with:
		| Property | Value |
		| Width    | 200   |
		| Height   | 100   |
		| Stretch  | Fill  |
	When "pic" gets the SVG "TwoHalves", leaves the tree and comes back, while a web server is about to answer "200/picture"
	And the frame is captured
	Then the source and the elements raised once each, on the UI thread, "Opened, pic.ImageOpened"
	And the leftmost 90 pixels of "pic" are uniformly "Red"
	And the rightmost 90 pixels of "pic" are uniformly "Blue"

Scenario: An Image that has left the tree and come back draws the document its source gets after that
	Given the application shows a StackPanel named "board"
	And the layout "board" holds an SvgImage named "pic" with:
		| Property | Value |
		| Width    | 200   |
		| Height   | 100   |
		| Stretch  | Fill  |
	And the SVG "TwoHalves" of "pic" is loaded
	And the frame is captured
	And "pic" leaves the tree and comes back
	And the frame is captured
	When the SVG "TallGreen" of "pic" is loaded
	And the frame is captured
	Then the top half of the region of "pic" is uniformly "Green"
	And the region of "pic" does not contain "Red"
