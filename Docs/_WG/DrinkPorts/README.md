# Drink ports

Food and drink ported from other forks: eleven cocktails and fill-level glasses from Space Station 14, frozen treats
and angostura bitters from Delta-V, pomegranates from The Den and nineteen bar drinks from Floof Station. The
ported content keeps the folders and IDs of its source; this module holds the credits and lists the edited files.
Players mix the drinks as usual, buy the new ingredients from the bar and seed vendors, and find the recipes in the
drinks guidebook, with frozen treats on their own page.

## Credits

| Part | Source | Authors | Code | Assets |
|---|---|---|---|---|
| Cocktails and fill-level glass sprites | [space-station-14#33570](https://github.com/space-wizards/space-station-14/pull/33570), commit `80e674a9` | RedBookcase | MIT, Copyright (c) 2017-2025 Space Wizards Federation | CC-BY-SA-3.0, as each `meta.json` states |
| Angostura bitters | [Delta-v#2464](https://github.com/DeltaV-Station/Delta-v/pull/2464), commit `1ebdedf5` | BlitzTheSquishy | AGPL-3.0 | CC-BY-SA-3.0 |
| Frozen treats | [Delta-v#5943](https://github.com/DeltaV-Station/Delta-v/pull/5943), commit `7953b046` | robobozu | AGPL-3.0 | CC-BY-SA-3.0, as each `meta.json` states |
| Pomegranates | The Den, `TheDenTwo#92`, commit `a7d7dae0` (read from the copy at [portfiend/TheDenTwo](https://github.com/portfiend/TheDenTwo)) | portfiend; growth stages by Chaoticaa; base art from vgstation13 | MIT | CC-BY-SA-3.0 |
| Floof bar drinks | [Floof-Station/space-station-14#115](https://github.com/Floof-Station/space-station-14/pull/115), commit `5abd4b03` | Pachat-Kas, Raikyr0; sprites by Dakota Haven (dakodragon) and Gabriel08 | AGPL-3.0 | CC-BY-3.0, as each `meta.json` states |

Changes from the sources:

- The upstream pull request's ethanol values for sake, red mead and pina colada are left out.
- Delta-V's `ReagentCondition` and drowsiness removal use this repository's effect names, its footstep sound is the
  sticky one, and the rainbow sherbet flavor has its missing string.
- The Den's pomelustine reagent, its recipe and its guidebook page are left out.
- Floof's `Bloodstream` metabolisms are `Drink` here, and Dirty Wastelander has a priority over whiskey soda.
