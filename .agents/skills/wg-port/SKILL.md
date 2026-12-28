---
name: wg-port
description: Licensing, credit and dependency rules for porting. Use before bringing code, sprites, sounds or maps into Wolfgate from another fork, SS13 or anywhere else, and before rebuilding another project's feature.
---

# Porting

**Nothing is ported from Starlight,** code or assets. The owner decided this on 2026-12-28. What is already here stays, and its marker rules still apply (skill `wg-modules`).

## Before you copy anything

1. Check that the feature isn't already here: `python Tools/_WG/Ci/modules.py --find <words>`, then grep.
2. Check that the systems and components it depends on exist here. HardLight in particular has renames and systems Wolfgate lacks.
3. Read each source file's license: its SPDX header, else the source repository's `REUSE.toml`, `LEGAL.md` or README, including any cutoff commit where that fork changed license.
4. Report what you found, with the licenses, before building.

## What can come in

| | Yes | No |
|---|---|---|
| Code | MIT, MPL-2.0, AGPL-3.0, GPL-3.0, GPL-2.0-or-later | GPL-2.0-only, non-commercial, custom, or no stated license |
| Assets | CC0, CC-BY, CC-BY-SA | No stated license |

- For anything in the No column, or a license not listed, stop and ask the owner.
- A CC-BY-NC-SA asset has to be removed for any commercial use. Name each one in the pull request.

## Rebuilding a feature instead

Allowed, whatever the original's license. Work from what the feature does in the game and write new code. Don't read the original source and reword it: that is a copy.

## Credit

- In the module README: the source pull request or commit, its author, and the license of its code and of its assets. MIT code keeps its original copyright line there.
- Give the port commit a `Co-authored-by:` trailer for each original author, with their GitHub noreply address.
- Keep each asset's `license` and `copyright` in its `meta.json` or `attributions.yml`. Name the original author and source, not Wolfgate.
- Never remove or change an existing SPDX header or copyright line.

## Mixing licenses

- MPL-2.0 is per file, and a marked edit to such a file is MPL-2.0 too. Don't move MPL code into `_WG` or into a file under another license.
- Don't paste AGPL code into an MIT or MPL-2.0 file. Put it in a `_WG` system.
- `_WG` files take no license header. They are AGPL-3.0 unless their module README says otherwise. `MARKERS.md` is Frontier's convention and doesn't apply here.
- `LEGAL.md` and the License section of `README.md` list which parts of Wolfgate are under which license.

`Docs/_WG/Contributing/AI_POLICY.md` applies to every port.
