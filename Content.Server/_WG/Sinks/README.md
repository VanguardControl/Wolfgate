# Sinks

What players do at a sink besides filling containers. Clicking one with an empty hand, or picking **Wash Hands** from its
menu, takes 2 seconds and 5u of clean water, and washes blood and other stains off the player's bare skin and worn
gloves, and blood off their outer clothes (the jumpsuit when nothing is worn over it). It leaves shoes, other stains on
clothes, fingerprints, fibres, DNA, gunshot residue and scent alone; a shower washes those.

Clicking a sink with a rag, towel or mop wrings everything but water into the drain, then fills it from the tap. **Wring
Out** in the sink's menu empties it into the drain. A tank with something else poured in still wets a rag, with the mix it
holds, but won't wash hands. If the rag or the sink itself is stained, the first click cleans that (`WGCoatingSystem`).

Entry points: `WGSinkSystem` and `WGSinkComponent`, on `SinkEmpty` and so on every sink. Set `tap: false` on something
built from a sink that has no tap, as the ice box does. `WGSinkSystem.TryGetCleanWater` checks the tank for anything
else that needs clean water from a sink.
