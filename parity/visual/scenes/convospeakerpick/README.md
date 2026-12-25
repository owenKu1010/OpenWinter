# convospeakerpick — a line whose Speaker tag is not at hand

A reply offers two entries that differ only by their `Speaker` field: `sp_dlg` entry 1 is
spoken by the tag `sp_t`, entry 2 is the owner's own line. `vis_main` spawns one creature
tagged `sp_t` per case at a measured distance from the player and logs which entry's script
ran (`picked_speaker` / `picked_owner`).

`python tools/visual/visual.py build convospeakerpick` then
`... run convospeakerpick --only nwn --silent --tag _pick`; readings land in
`out/visual/shots/vis_convospeakerpick_pick/nwn/notes.txt` (GBK: `iconv -f gbk -t utf-8`).

Measured on the original (`nwmain`, 25 Dec 2026):

| d(speaker, player) | d(speaker, owner) | entry shown |
|--------------------|-------------------|-------------|
| 11.60 m | 6.60 m | speaker |
| 12.00 m | 9.80 m | speaker |
| 12.15 m | 9.95 m | speaker |
| 12.20 m | 10.00 m | owner |
| 12.50 m | 10.30 m | owner |
| 15.00 m | 12.80 m | owner |

And from the earlier sweeps of the same scene (kept in the run logs):

- speaker missing entirely, in another area, or dead → the owner's entry (line skipped);
- speaker 9 m from the player and 10.5 m from the owner → speaker (the range is to the
  **player**, not to the owner);
- a `StartingList` whose first entry names a missing speaker moves on to the next start
  entry; when every start entry is out the conversation does not start at all.

`OpenWinter.Game.Conversations.ConversationService` applies the same rule:
`SpeakerRange = 12.19f`, `SpeakerPresent` / `AtHand` / `LineSpeaker`
(`tests/OpenWinter.Tests/ConversationSpeakerTests.cs`).

The scene keeps only the cases above; the earlier specialness (missing / another area /
dead tags, 30 m away, `StartingList` order) was measured with throwaway variants of this
folder and is described here rather than kept as dead code.
