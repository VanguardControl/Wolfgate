# Sentries

Deployed ASMGT sentries (the CSec and civilian models) keep a list of who they spare (`WGSentryListComponent`,
`WGSentryListSystem`). They still spare their own faction and whoever stood within 3 m when they were set down
(`NPCImprintingOnSpawnBehaviour`); those people alone can edit the list. Swiping an ID card or a PDA adds or drops that
card, and the sentry's right-click menu adds or drops a job, from the jobs of the people within 10 m. Examining the
sentry shows the list, and packing it up clears it.

A sentry with a list reads the IDs within 25 m once a second, and at once when the list changes. It goes by the card a
person wears or holds, by its job icon, so a stolen or forged ID gets past it, and someone who takes theirs off is a
target again within a second. A sentry with no list does no work.
