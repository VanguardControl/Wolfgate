## The window title: the server's name, then the shift details.

wg-title-screen-window = { $name } — { $details }
wg-title-screen-separator = {" · "}
wg-title-screen-shift = Shift #{ $round }
wg-title-screen-lobby = Lobby
wg-title-screen-duration = { $hours ->
    [0] { $minutes }m
   *[other] { $hours }h { $minutes }m
}
wg-title-screen-players = { $count } { $count ->
    [one] Player
   *[other] Players
}
wg-title-screen-defcon = DEFCON { $level }

## The lobby's test merge panel and the description window.

wg-title-screen-test-merges = Test Merges
wg-title-screen-test-merge-title = #{ $number } { $title }
wg-title-screen-test-merge-author = by { $author }
wg-title-screen-test-merge-description-tooltip = Read pull request #{ $number }'s description.
wg-title-screen-test-merge-open = Open on GitHub
wg-title-screen-test-merge-open-pr-tooltip = Open pull request #{ $number } on GitHub.
wg-title-screen-test-merge-no-description = This build doesn't include the pull request's description.
wg-title-screen-test-merge-no-test-notes = The description has no testing notes.
wg-title-screen-test-merge-notes-cut = This build only carries the start of the description, and the testing notes weren't in it.

## The neon rule's effects, as the SSymphony panel lists them.

wg-title-screen-neon-sweep = Calibration Sweep
wg-title-screen-neon-sweep-description = A cream highlight runs the length of the rule once. Comes at random, every 45 to 90 seconds.
wg-title-screen-neon-stutter = Tube Stutter
wg-title-screen-neon-stutter-description = The rule dips twice and settles, like neon catching. Comes at random every few minutes, and once as the lobby opens.
wg-title-screen-neon-ticks = Registration Ticks
wg-title-screen-neon-ticks-description = Fine ticks fade in above and below the rule, hold and fade out. Comes at random every few minutes.
wg-title-screen-neon-pulse = Signal Pulse
wg-title-screen-neon-pulse-description = A pulse runs out both ways from under the pointer when it comes onto the title.
wg-title-screen-neon-charge = Ready Charge
wg-title-screen-neon-charge-description = The colours race and the glow brightens when a player presses Join Round, then ease back.
