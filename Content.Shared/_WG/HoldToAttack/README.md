# HoldToAttack

An accessibility option, off by default: **Hold to Keep Attacking** in the options' Accessibility tab. While it is on,
holding the attack button repeats light melee swings and semi-automatic shots at the weapon's normal rate.

It runs on the player's own client. When the weapon is ready again, the client sends the same stop and attack requests
that letting go and clicking would, so the server's cooldowns still set the rate and a modified client gains nothing.
`WGHoldToAttackSystem` decides when to repeat, and `MeleeWeaponSystem` and `GunSystem` on the client ask it.

These still need a press each time:

- heavy attacks, shoves and blinks, which are on the secondary button;
- guns worked by hand between shots (pump shotguns, bolt-action rifles, the flare gun);
- weapons with `WGDeliberateAttack`: launchers, mech missile racks, vehicle cannons and rockets, wands;
- a swing that uses the item up on whoever it hits: flashes, handcuffs, hyposprays, open drinks and beakers.
