# FarCall

A call loud enough to carry across a ship or a wide stretch of ground, such as a Canine's howl. Everyone in earshot
hears it from the side it comes from and reads the direction and a rough distance. Those who have the same call also
read the caller's name, and can click an alert to answer. Each answer tells the caller which way that one is.

To give a race its own call:

- Write a `wgFarCall` prototype (`WGFarCallPrototype`): the action, the range, the emote or sound, the lines people
  read, and an alert whose `clickEvent` is `!type:WGAskAlertEvent`. Leave the alert out for a call nobody answers. The
  action's `useDelay` is the cooldown.
- Put `WGFarCaller` with that call on the mob.

How it carries (`WGFarCallSystem.Reach`):

- Each airtight tile on the straight line takes `wallLoss` tiles off the range.
- Space between two hulls stops it. Inside one hull an open stretch counts as a wall.
- The caller and the listener both need air around them. The deaf, the sleeping and ghosts hear nothing.

The name is the one people see (`Identity`), so a covered face hides it, and someone cloaked is not named at all.
Directions follow the listener's own screen (`WayTo`): north is up.
