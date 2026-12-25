Feature: NumberBox
	A NumberBox given a header shows it above the number, though its template only builds the
	header once the control asks for it.

Scenario: A NumberBox shows the header it was given
	Given the application shows a NumberBox named "size" with:
		| Property | Value |
		| Width    | 300   |
		| Value    | 1     |
		| Header   | Size: |
	When the frame is captured
	Then the header of the NumberBox "size" carries the text "Size:"
	And the region of "HeaderContentPresenter" has ink
	And the Value of "size" is 1
