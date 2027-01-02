# Espers: staff notes

The [module overview](../../../Content.Server/_WG/Psionics/README.md) lists the systems and player controls. The
[lab checklist](LAB.md) tests them.

## Running events

Open the Esper Panel in the Wolfgate admin tab or run `wg_esperpanel`. Both need Event or Fun access.

- Pick a character to send them a Whisper or a Vision. They read what you type. Left blank, a Whisper takes one of the
  server's lines and a Vision has no words.
- An announcement or an Atmosphere effect reaches everyone.
- `wg_psion response <player> <effect>` does the same from the console, and `wg_anomaly` moves the anomaly.
- The admin log keeps all of it.

Automatic responses and offers are off by default. `wg.psionics.response.autonomy` turns the responses on, and offers
need `wg.psionics.response.offers` as well. Neither gets round consent or who can be an Esper.

## On a side server

A side server shares the main server's characters and saves nothing of value but money. An Esper arrives as they are and their powers work.
They don't grow there, a Handler can't sign for them, no shrine calls or takes them, and neither the quiescent lobe nor a relic wakes anybody.
What you change with the Esper Panel or `wg_psion` lasts until the round ends, or until the main server has saved something new about them. It
doesn't go along to the main server, and a zone that goes to sleep forgets it.

## A server's own lines

The server reads `psionics-stories.json` from the root of its writable user data directory, once, as it starts. Without
one it uses the built-in text. A file with a mistake in it is left out whole, with a warning in the log.

```json
{
  "whispers": ["One."],
  "visions": ["Two."],
  "sightings": ["Three."],
  "riddles": [
    { "question": "Which number is even?", "answers": ["One", "Two", "Three", "Five"], "correct": 1 }
  ]
}
```

Every list is optional and takes the place of the built-in lines for its own effect. A sighting goes to an Esper who comes
near the anomaly. Riddles join the ordinary questions at a shrine: `correct` counts from zero in the order written here, and
the server shuffles the answers before it sends them.

Use UTF-8, at most 256 KiB and 128 entries to a list. A line or a question is plain text of up to 200 characters. A riddle has
four different answers of up to 80 characters. Restart the server to read it again.

## Known limits

- **Stop and predicted shots.** A hit that the shooter's own client reports on someone inside a dome, before the dome
  has caught that round, still lands. The shooter may also see an impact that did no damage.
- **A Gate checks engines once.** The far ship's engines and both hulls' noise are checked when the rifts open. A
  ship that lights its engines afterwards does not close them.
