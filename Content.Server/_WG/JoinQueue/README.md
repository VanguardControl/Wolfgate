# JoinQueue

Decides how many players are in the round, and where the others wait.

- A seat is the right to have a body in the round. There are `wg.join_queue.seats` (140), or as many as
  `game.soft_max_players` if that is lower. The lobby and watching as a ghost need none.
- The waiting room lets `wg.join_queue.waiting_room` (100) more players connect than there are seats. They use the lobby
  or observe until they have a seat.
- When the waiting room is full too, a player waits on the queue screen, connected but not in the game.

Seats need the lobby (`game.lobbyenabled`), and a side server (module `SideServer`) has none: people wake there in the
bodies they left, and ask for no seat. Where there are no seats, or `wg.join_queue.seats` is 0, `game.soft_max_players` is the
number of players who may be connected, and the rest wait on the queue screen. `wg.join_queue.enabled` turns off all of
it: everyone waiting is let in, and a full server refuses players.

`net.max_connections` must be at least the seats, the waiting room and `wg.join_queue.max_size` together: 290 with the
defaults, and 350 with the 200 seats there may be when they follow the load. The engine allows 256 unless it is set, and
turns the rest away before they can wait. The server logs a warning at start when it is too low.

## Seats

While a seat is free, whoever wants one gets it and nobody is told anything. Once all are taken:

- Everyone in the lobby is in line, in the order they came. A ghost gets in line by asking for a body, or with the button
  of the seat panel. The panel is in the lobby, above the character creator, and over the buttons of a ghost. It says
  where the player stands, and the lobby's join button says so too.
- A seat that comes free is offered to the first in line, who gets a chat line, a sound and a window flash, and has
  `wg.join_queue.offer_seconds` (120) to take it. After that it goes to the next. A player who missed a seat keeps their
  place and is passed over until they say they are ready. Anyone in line can let others go first in the same way.
- A seat without a body, held by a ghost or by someone in the lobby, goes to the next in line after
  `wg.join_queue.seat_empty_minutes` (10, 0 turns it off). Its holder is told a minute before, and goes to the front of
  the line. Nobody loses a seat while there is no one waiting, and someone in a body keeps theirs however long they are
  idle.
- Someone who disconnects keeps their place in line, or a seat without a body, for `wg.join_queue.hold_seconds` (120).
  A seat with a body is free at once. Its holder goes straight back to the body when they return.
- When a round starts, the ready players get the seats: first those who had one when the last round ended, then by the
  line, then in the order they came. A crew's host goes before the crew, which can't start without them. The others stay
  in the lobby, in line.

These ask for a seat (`WGSeatSystem.TryTake`) and do nothing for a player who gets none: joining a station, starting or
joining a crew, joining as a company rank, ghost roles and their raffles, parasites and xeno larvae, and waking from
cryosleep. Shared code asks with `WGSeatWantedEvent`. Whoever gets a body in another way has a seat from then on, whether
one was free or not: a player staff spawned, one who was revived, one who reconnects to their body. Until someone leaves
there are then more players in the round than seats.

Admins whom the player cap leaves out (`admin.admins_count_for_max_players`) take nobody's seat. Two groups never wait for
one: admins who bypass the cap (`admin.bypass_max_players`), and players with the panel's Skip the queue permission. With
every seat taken they get one past the limit. They have no place in line either: when a seat of theirs ends they take
another as soon as they want one.

The panel's Join queue tab lists the line for seats too. Staff can offer one to anybody in line, ahead of the others and
though all are taken. The player has the usual time to take it. If they don't and nobody else waits, they are in line as
before.

`WGSeatSystem.InPlay` counts the players with a body. What grows with the number of players goes by it: encounters,
campaigns, events, contracts and trade. What is decided before they have spawned goes by
`JoinQueueManager.ExpectedPlayers`, which is everyone connected, up to the number of seats: the choice of the map, the role
timers and whitelists (`game.dynamic_roles`) and the stock the sector opens with.

`WGSeatBook` holds the rules and knows nothing of the game; `WGSeatSystem` tells it once a second who is where, and sends
each player a `WGSeatStateEvent` when their place changes. The client's `WGSeatClientSystem` keeps the last one, and
`WGSeatPanel` and `LobbyState.Seats.cs` show it.

## Seats by the load

With `wg.join_queue.load_seats` on, more seats open while the server has time to spare. It is off by default: the server
then works out how many seats there would be, and only logs them and puts them on its gauges.

Every five seconds `WGSeatLoadSystem` takes the limit, `wg.join_queue.load_limit_ms` (28), and subtracts three things:

- The work in a tick, averaged over `wg.join_queue.load_average_seconds` (300). A single tick counts for 100 ms at most, so
  that the start of a round or another freeze doesn't close seats for minutes.
- What the round will still add by itself. That is `wg.join_queue.load_growth_ms` (11) at its start, 55% of it after an
  hour, 27% after two, 12% after three and nothing after four.
- What new players will still add. Each one costs `wg.join_queue.load_later_ms` (0.145) more half an hour after they join
  than at first, as the world grows around them. Players who leave are subtracted from those who join, and the ones who
  are there when a round starts are part of its own growth.

What is left, divided by `wg.join_queue.load_seat_ms` (0.19) a player, is how many more players fit. Seats for them open
at `wg.join_queue.load_seats_a_minute` (3), also when this is turned on in the middle of a round. There are never fewer
seats than `wg.join_queue.seats` and never more than `wg.join_queue.load_most_seats` (200), which opens none when it is the
lower of the two. `game.soft_max_players` limits both.

When the server gets busier, seats nobody has close at once. Nobody loses a seat they have or were offered, but the seat
of someone who leaves closes too while there are more than `wg.join_queue.seats`. Each round starts with that number.

`WGSeatPlanner` holds the rules. The gauge `wg_seats` has the seats that are open and taken, those there would be by the
load, and the players in line who would take one now. `wg_seats_load_ms` has the limit and the three parts above. At most
every five minutes the log says how many seats there are by the load, and why.

The growth and the costs were measured on WUFF between 26 December 2026 and 2 January 2027, with up to 137 players in the
round. Set `wg.join_queue.load_growth_ms` lower once a round grows less.

## Queue screen

A player on the queue screen sees how full the server is, their place, how long they have waited and a rough estimate of
the wait. When someone leaves, the first in line joins the lobby or the game as usual.

While they wait they can play every game of the Gamehub (`wgGame` prototypes) from buttons on the screen. Freedoom runs
with no cabinet, so nobody else hears it and finished levels win nothing, and its window closes when they are let in. The
Powder Toy keeps its window, so no drawing is lost. The moproach from the connect screen wanders about asking for spills, mopping up any the player clicks onto the background.

- Admins who bypass the cap and players who already reached the lobby this round skip the queue, as they skip the cap.
- While players wait here, someone who has sat inactive in the lobby for `wg.join_queue.lobby_idle_minutes` (10, 0 turns it
  off) is disconnected to make room. They get a chat warning and a window flash a minute before. The longest idle go
  first, and only as many as it takes to let everyone waiting in. Admins, players in the round and those in line for a
  seat stay. A player disconnected this way waits in the queue if they come back. Clients in the lobby report mouse and
  keyboard use, so time in the character editor counts as active.
- A round restart leaves waiting players out of the lobby, so they can't ready up past the queue. Admins see
  "waiting in the join queue" when a player starts waiting and "joined from the join queue" when let in.
- A queued player who disconnects keeps their place for `wg.join_queue.hold_seconds` (120). A slot that opens while
  they are away goes to the next connected player, and their place stays.
- The queue holds `wg.join_queue.max_size` (50) players; past that the server refuses the connection as before.
  `wg.join_queue.enabled` turns the queue off, and everyone waiting is then let in.
- Staff see the queue in the SSymphony panel's Join queue tab and can let a waiting player in at once, past the queue and
  the cap. Admins in game see who did it, and it goes in the admin log. It doesn't count as an opening for the estimate.
- Players whose Discord role holds the panel's Skip the queue permission never wait, as long as their Discord is linked to
  their account. They join past the cap, also when the queue itself is full or off, and don't wait for a seat. The panel
  sends who they are to `POST /symphony/queue/skip`; one who is already waiting when the list arrives is let in.
- The engine's `net.max_connections` must be above the cap plus the queue size, or the engine refuses the connection
  before the queue sees it.
- Waiting players don't count towards the cap or the lobby's player count. The hub and launcher show the seats as the
  cap, and count everyone who is connected, so a full server with players waiting reads over its cap (180/140).
  `wg.join_queue.count_in_status` off leaves out those in either line.

`JoinQueueManager` (server) decides at `SessionStatus.Connected` whether a player joins or waits, where `GameTicker`
would call `JoinGame`. It lets players in when someone disconnects, when the cap changes, and on its tick. The order,
held places and the estimate are `JoinQueueLine`, which seats use too; the estimate is the pace of the last ten openings (players let in together count as one) times the player's
place, and is unknown until two slots have opened. Each change sends every waiting player a `MsgJoinQueueUpdate`, and
at least every ten seconds.

The panel reads `GET /symphony/queue` (`SymphonyQueueSystem`): `enabled`, `players`, `cap`, `places` (held places included),
`max_size`, `hold_seconds` and `waiting`, the connected players in order, each with `user_id`, `name`, `position`,
`waited_seconds`, `estimate_seconds` (null while unknown) and `admin`. `seats` is null without a round or without seats, and
otherwise has `open`, `taken` (held and offered ones included), `offered` and its own `waiting`, with the fields above and
`state`, `offer_seconds` and `watching` (as a ghost).

- `waiting` takes the next seat, and `offered` has one to take.
- `paused` is passed over until they say they are ready. They let others go first, missed a seat, or had one without a
  body that went to someone else.
- `position` is 0 for a player with an offer, who keeps their place. It is also 0 for a `paused` one while a seat is free,
  which they can take at once.

`POST /symphony/queue/admit` calls `JoinQueueManager.LetIn`, then `WGSeatSystem.LetIn`.

`LobbyIdleSystem` checks the lobby once a second, and `LobbyIdleList` keeps the clocks and picks who is warned and
removed; seats without a body go by it too. The client's `LobbyActivitySystem` sends `LobbyActivityEvent` at most every ten seconds.

The client's `JoinQueueManager` switches to `JoinQueueState` on the first message. `JoinQueueScreen` draws it in the
join console's look (`_WG/JoinProgress`) and counts the timers between messages. When the run level reaches `InGame`
the player was let in: the screen says so until the lobby or the game takes over, and the window flashes.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/JoinQueue/GameTicker.JoinQueue.cs`](GameTicker.JoinQueue.cs)
- [`Content.Server/_WG/JoinQueue/JoinQueueLine.cs`](JoinQueueLine.cs)
- [`Content.Server/_WG/JoinQueue/JoinQueueManager.cs`](JoinQueueManager.cs)
- [`Content.Server/_WG/JoinQueue/JoinQueueManager.Panel.cs`](JoinQueueManager.Panel.cs)
- [`Content.Server/_WG/JoinQueue/JoinQueueSystem.cs`](JoinQueueSystem.cs)
- [`Content.Server/_WG/JoinQueue/LobbyIdleList.cs`](LobbyIdleList.cs)
- [`Content.Server/_WG/JoinQueue/LobbyIdleSystem.cs`](LobbyIdleSystem.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatBook.cs`](WGSeatBook.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatLoadCVars.cs`](WGSeatLoadCVars.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatLoadSystem.cs`](WGSeatLoadSystem.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatPlanner.cs`](WGSeatPlanner.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatSystem.cs`](WGSeatSystem.cs)
- [`Content.Server/_WG/JoinQueue/WGSeatSystem.Panel.cs`](WGSeatSystem.Panel.cs)

### Shared

- [`Content.Shared/_WG/JoinQueue/JoinQueueCVars.cs`](../../../Content.Shared/_WG/JoinQueue/JoinQueueCVars.cs)
- [`Content.Shared/_WG/JoinQueue/LobbyActivityEvents.cs`](../../../Content.Shared/_WG/JoinQueue/LobbyActivityEvents.cs)
- [`Content.Shared/_WG/JoinQueue/MsgJoinQueueUpdate.cs`](../../../Content.Shared/_WG/JoinQueue/MsgJoinQueueUpdate.cs)
- [`Content.Shared/_WG/JoinQueue/WGSeatEvents.cs`](../../../Content.Shared/_WG/JoinQueue/WGSeatEvents.cs)

### Client

- [`Content.Client/_WG/JoinQueue/JoinQueueManager.cs`](../../../Content.Client/_WG/JoinQueue/JoinQueueManager.cs)
- [`Content.Client/_WG/JoinQueue/JoinQueueScreen.cs`](../../../Content.Client/_WG/JoinQueue/JoinQueueScreen.cs)
- [`Content.Client/_WG/JoinQueue/JoinQueueState.cs`](../../../Content.Client/_WG/JoinQueue/JoinQueueState.cs)
- [`Content.Client/_WG/JoinQueue/JoinQueueText.cs`](../../../Content.Client/_WG/JoinQueue/JoinQueueText.cs)
- [`Content.Client/_WG/JoinQueue/LobbyActivitySystem.cs`](../../../Content.Client/_WG/JoinQueue/LobbyActivitySystem.cs)
- [`Content.Client/_WG/JoinQueue/LobbyState.Seats.cs`](../../../Content.Client/_WG/JoinQueue/LobbyState.Seats.cs)
- [`Content.Client/_WG/JoinQueue/WGSeatClientSystem.cs`](../../../Content.Client/_WG/JoinQueue/WGSeatClientSystem.cs)
- [`Content.Client/_WG/JoinQueue/WGSeatPanel.cs`](../../../Content.Client/_WG/JoinQueue/WGSeatPanel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/JoinQueue/ExpectedPlayersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/JoinQueue/ExpectedPlayersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/JoinQueue/JoinQueueArcadeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/JoinQueue/JoinQueueArcadeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/JoinQueue/JoinQueueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/JoinQueue/JoinQueueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/JoinQueue/LobbyIdleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/JoinQueue/LobbyIdleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/JoinQueue/SeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/JoinQueue/SeatTest.cs)

### Unit tests

- [`Content.Tests/_WG/JoinQueue/JoinQueueLineTest.cs`](../../../Content.Tests/_WG/JoinQueue/JoinQueueLineTest.cs)
- [`Content.Tests/_WG/JoinQueue/LobbyIdleListTest.cs`](../../../Content.Tests/_WG/JoinQueue/LobbyIdleListTest.cs)
- [`Content.Tests/_WG/JoinQueue/WGSeatBookTest.cs`](../../../Content.Tests/_WG/JoinQueue/WGSeatBookTest.cs)
- [`Content.Tests/_WG/JoinQueue/WGSeatPlannerTest.cs`](../../../Content.Tests/_WG/JoinQueue/WGSeatPlannerTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/JoinQueue/join-queue.ftl`](../../../Resources/Locale/en-US/_WG/JoinQueue/join-queue.ftl)
- [`Resources/Locale/en-US/_WG/JoinQueue/seat-load.ftl`](../../../Resources/Locale/en-US/_WG/JoinQueue/seat-load.ftl)
- [`Resources/Locale/en-US/_WG/JoinQueue/seats.ftl`](../../../Resources/Locale/en-US/_WG/JoinQueue/seats.ftl)

## Non-modular edits

- [`Content.Client/_NF/CryoSleep/CryosleepWakeupWindow.cs`](../../../Content.Client/_NF/CryoSleep/CryosleepWakeupWindow.cs): no seat in the round is free, and one may be later
- [`Content.Client/Entry/EntryPoint.cs`](../../../Content.Client/Entry/EntryPoint.cs): register the queue message
- [`Content.Client/IoC/ClientContentIoC.cs`](../../../Content.Client/IoC/ClientContentIoC.cs): shows the queue screen when the server is full
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml)
  - joinQueue namespace for the seat panel
  - where the player stands with a seat in the round; above the character creator too, which hides the menu and the chat
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml)
  - joinQueue namespace for the seat panel
  - the seat panel stands over the buttons, in a holder without a height so they stay where they are
  - closes the box that holds the seat panel and the buttons
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs): the seat panel is centred over the buttons and grows upward
- [`Content.Server/_Mono/DynamicRoles/DynamicRoleSystem.cs`](../../_Mono/DynamicRoles/DynamicRoleSystem.cs): players the round has no seat for don't count
- [`Content.Server/_NF/CryoSleep/CryoSleepSystem.Returning.cs`](../../_NF/CryoSleep/CryoSleepSystem.Returning.cs): a full round gives the player a place in line instead
- [`Content.Server/Connection/ConnectionManager.cs`](../../Connection/ConnectionManager.cs): queued players aren't playing, and a full server lets a player in to wait
- [`Content.Server/Connection/ConnectionManager.Whitelist.cs`](../../Connection/ConnectionManager.Whitelist.cs): players waiting in the queue aren't playing
- [`Content.Server/Entry/EntryPoint.cs`](../../Entry/EntryPoint.cs): holds players a full server has no slot for
- [`Content.Server/GameTicking/Commands/JoinGameCommand.cs`](../../GameTicking/Commands/JoinGameCommand.cs): a full round gives the player a place in line instead
- [`Content.Server/GameTicking/GameTicker.Lobby.cs`](../../GameTicking/GameTicker.Lobby.cs): players waiting in the queue aren't in the lobby
- [`Content.Server/GameTicking/GameTicker.Player.cs`](../../GameTicking/GameTicker.Player.cs)
  - a full server holds the player in the queue instead
  - a queued player is announced as waiting; the queue announces them when let in
- [`Content.Server/GameTicking/GameTicker.RoundFlow.cs`](../../GameTicking/GameTicker.RoundFlow.cs)
  - players waiting in the queue stay out of the lobby until let in
  - players waiting in the queue get no lobby status until let in
- [`Content.Server/GameTicking/GameTicker.Spawning.cs`](../../GameTicking/GameTicker.Spawning.cs): those without a seat in the round stay in the lobby
- [`Content.Server/GameTicking/GameTicker.StatusShell.cs`](../../GameTicking/GameTicker.StatusShell.cs): waiting players only count when wg.join_queue.count_in_status is on
- [`Content.Server/Ghost/Roles/GhostRoleSystem.cs`](../../Ghost/Roles/GhostRoleSystem.cs)
  - can't win without a seat in the round, which may be someone else's since they entered
  - a full round gives the player a place in line instead
- [`Content.Server/IoC/ServerContentIoC.cs`](../../IoC/ServerContentIoC.cs): holds players a full server has no slot for
- [`Content.Server/Maps/GameMapManager.cs`](../../Maps/GameMapManager.cs): players the round has no seat for don't count
- [`Content.Server/StationEvents/EventManagerSystem.cs`](../../StationEvents/EventManagerSystem.cs): those in the lobby and the ghosts don't count
- [`Content.Shared/_NF/CryoSleep/SharedCryoSleepSystem.cs`](../../../Content.Shared/_NF/CryoSleep/SharedCryoSleepSystem.cs): no seat in the round is free

<!-- WOLFGATE-GENERATED END -->
