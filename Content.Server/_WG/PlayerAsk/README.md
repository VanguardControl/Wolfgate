# PlayerAsk

Asks a player before something is done to them. The question is an alert with a time limit: a click says yes, and
leaving it alone says no.

- Make an alert whose `clickEvent` is `!type:WGAskAlertEvent`, and call `WGPlayerAskSystem.TryAsk` with it.
- A yes arrives as `WGAskAcceptedEvent` on the one who asked. Check there that both can still do it: the players may
  have moved or been hurt since.
- A player has one question per alert at a time. After one runs out, the same asker waits ten seconds.
