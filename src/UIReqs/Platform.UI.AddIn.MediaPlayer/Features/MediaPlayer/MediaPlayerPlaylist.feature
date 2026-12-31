@needs-libvlc
Feature: Playing a playlist
	A player goes through a playlist by itself: each item plays once, in order, and after the last
	one it stops, or starts again with the first when the list repeats. A player that repeats one
	media plays the current item again and again. An application may also move in the list, and add
	or remove items while it plays.
	The items are sounds of digital silence, made at run time, and no two of a list are equally
	long: a number in a playlist is a length in milliseconds, and the length a player reports when
	a media has ended says which item that was. Nothing is heard, as everywhere in this suite.
	Deliberately out of scope: gapless playback and shuffling, which the player does not have.

Scenario: Each item plays once, in order, and then the player stops
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500, 1700, 1900" is given to "player"
	When "player" is played
	Then "player" ends "1300, 1500, 1700, 1900"
	And "player" ends nothing more for 3000 milliseconds
	And "player" changed its source 3 times since it was given its playlist

Scenario: A playlist that repeats starts again with its first item
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500" is given to "player"
	And "player" repeats "all"
	When "player" is played
	Then "player" ends "1300, 1500, 1300, 1500, 1300"

Scenario Outline: A player that repeats one media plays the current one again
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "<items>" is given to "player"
	And "player" repeats "one"
	When "player" is played
	Then "player" ends "1300, 1300, 1300"

	Examples:
		| items      |
		| 1300       |
		| 1300, 1500 |

Scenario: Moving on and back plays the items from there
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500, 1700" is given to "player"
	When "player" is played
	And "player" moves to its next item
	Then "player" ends "1500, 1700"
	When "player" moves to its previous item
	Then "player" ends "1500, 1700"
	And "player" ends nothing more for 2500 milliseconds

Scenario: Moving on when the item has just ended moves by one
	# The end of a media reaches the application a moment after it: here the UI thread is busy.
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500, 1700, 1900" is given to "player"
	When "player" is played
	And "player" moves to its next item in a piece of work that began 2500 milliseconds earlier
	Then "player" ends "1500, 1700, 1900"

Scenario: An application that moves on in its MediaEnded handler moves by one
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500, 1700" is given to "player"
	And the application moves "player" to its next item each time a media ends
	When "player" is played
	Then "player" ends "1300, 1500, 1700"

Scenario: An item that is removed while the list plays does not cost another one
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, 1500, 1700, 1900" is given to "player"
	When "player" is played
	And "player" ends "1300"
	And the first item is removed from the playlist of "player"
	Then "player" ends "1500, 1700, 1900"

Scenario: The playlist goes on after an item that cannot be played
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1300, missing, 1500" is given to "player"
	When "player" is played
	Then "player" ends "1300, 1500"
	And "player" has failed 1 time

Scenario: A playlist that repeats and has nothing to play stops
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	When "player" repeats "all"
	And the playlist "missing, missing, missing" is given to "player"
	And "player" is played
	Then "player" ends nothing more for 2000 milliseconds
	And "player" has failed at most 6 times

Scenario: An item that cannot be played does not start a player that nobody asked to play
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "missing, 1300" is given to "player"
	Then "player" ends nothing more for 2500 milliseconds
	And "player" has failed 1 time
	When "player" is played
	Then "player" ends "1300"

Scenario: A player that was stopped plays again from the start
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1700" is given to "player"
	When "player" is played
	And the position of "player" passes 0.3 seconds within 6000 milliseconds
	And "player" is stopped
	And "player" is played
	Then "player" ends "1700"

Scenario: Short sounds are played to their end
	# A sound of about a second can still end early now and then, because the engine starts every
	# media paused; it must not be the rule.
	Given the application shows a MediaPlayerElement named "player" 800 by 450
	And the playlist "1100" is given to "player"
	And "player" repeats "one"
	When "player" is played
	Then at least 7 of the first 12 media of "player" play to their end
