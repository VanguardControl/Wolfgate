# RoundAllowance

How much of its biggest income an account and a crew are paid in full in a round. A payment asks `WGAllowanceSystem` how much
of it is paid: `Quote` to show a price, `Charge` once the money is on its way, and `Refund` for a price that was counted
but not paid out. What isn't paid goes to nobody. A company's cut is taken from what is left.

- **Account:** the first 2 million thalers pay in full, the next 2 million half, anything above a tenth
  (`wg.allowance.player_step`, `second_share`, `last_share`).
- **Crew:** the same with a step of 1.5 million for each member who was active in it that round, at least 3 and at most 12
  million (`crew_step_per_member`, `crew_step_min`, `crew_step_max`). Active means ten minutes in the crew, alive and at the
  keyboard (`active_minutes`), so taking people in just before a sale adds nothing.
- A payment is counted at its full price for the account and for its crew, and pays the smaller of the two results.
- A lump (a hull, a Scion) is cash for a whole crew: it counts for the crew once and in even parts for every member who is in
  the round.

Sources and their switches, all on: `captured_hulls` (Drydock module), `scions` (Remade), `contracts` (contract and story pay),
`bounties` (encounter rewards, kill bounties, encounter warrants, retaken sectors) and `fragments`. Not counted: wages,
salaries, retainers, interest, refunds, deposits that come back, ordinary cargo and ship sales, planetary and shipbreaking
warrants, and anything staff pay.

Nothing a player does resets a count, as it belongs to the account and stays for the round:

- Nobody's crew: only their own count applies.
- Leaving a crew, by choice, kick or respawn: they keep their count, and the crew keeps what they had in it.
- Joining: the crew's count goes up by what they have. Coming back only adds what they made since.
- A new crew, a Formed one too, starts with the sum of its members' counts.
- Disconnecting, dying, another character, another body: no change.

Whoever is paid less is told once at each step, for themselves and for the crew. The bank ledger on the PDA shows what is
left. A reduced payment is in the admin log with its full price.

Rollback: nothing is saved between rounds.
