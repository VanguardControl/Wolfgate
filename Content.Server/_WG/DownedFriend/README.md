# DownedFriend

A sense of where a friend lies hurt. While someone on the list is Downed, unconscious or dead within range, an alert
shows with an arrow turned toward the nearest of them. It gives a way, never a distance, a name or a spot.

- Put `WGDownedFriendSense` on the mob. Its `alert` can be the race's own; the icon has to be an arrow drawn pointing
  down.
- Call `WGDownedFriendSystem.SetFriends` whenever the list of friends changes. Ask those people first; this module
  doesn't.
- `IsDowned` says who counts as down.

The server looks once a second and only for bodies with friends on their list. Only the owner is sent the way.
