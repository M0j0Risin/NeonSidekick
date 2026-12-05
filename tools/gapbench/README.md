# GapBench material

Planted test material for `tools/GapBench.cs`, which runs `/plan gaps` and `/code-audit` headless against it and scores
what the model found. **Every bug and gap here is on purpose.** Keep this folder out of any audit of this repository.

- `repo/`: "shelf", a small Python lending library. Its tests pass (`python -m unittest discover -s tests -t .`) although
  it holds the planted bugs.
- `repo.expect.json`: the planted bugs (file, line, a snippet that must be on that line, severity, dimension) and two
  decoys that look wrong but aren't.
- `plans/<name>.md`: plans about `repo/`, each missing things on purpose. `plans/<name>.expect.json` beside each holds the
  planted gaps and the keywords that match a reported gap to them.

The model never sees this README or any `*.expect.json`: a run copies only `repo/` and the one plan.

## Running a bench

```
dotnet run tools/GapBench.cs -- --check                                  # the material is consistent; no model
dotnet run tools/GapBench.cs -- --url http://127.0.0.1:30000/v1          # every item, 3 runs each
dotnet run tools/GapBench.cs -- --url http://127.0.0.1:30000/v1 --runs 1 --only version-flag,audit
dotnet run tools/GapBench.cs -- --url http://127.0.0.1:30000/v1 --only audit --set CodeAuditLowKeepsStreak=true
dotnet run tools/GapBench.cs -- --score publish/gapbench/<folder>        # re-score saved runs
dotnet run tools/GapBench.cs -- --url http://127.0.0.1:30000/v1 --from publish/gapbench/<folder>,... --out publish/gapbench/<probe>
```

`--from` starts a new review on the final plan of each run whose review left a gap missed. It shows whether a look
without that review's memory names the gap; the report counts those caught in the new review's pass 1.

A bench uses the published exe (`publish/output`) and takes hours: a run can need 50 minutes on a 27B model.

- **Leave the model server to the bench.** Other requests slow its passes and skew the times.
- **Keep the server up.** A Docker server chosen in NeonSidekick is stopped when that app exits. Either leave the app
  open and idle for the whole bench, or start the container yourself (`docker start <name>`) with the app closed. The
  bench's own runs never start or stop a server.
- **Pass the server's real address**, such as a Docker server's published port. The app's `docker.localhost` and
  `embedded.localhost` addresses are refused.
- **A bench that stops can be resumed.** Run the same command with the same `--out` and the same `--set` pairs:
  finished runs are skipped. `--fresh` starts the folder over.
- **`--set Name=value` tries a setting.** The name is a `profile.json` key; a misspelled one is refused.
- **A run flagged `exit code 4`** had a review whose pass failed (a canceled pass, its limit and a stall don't count), or
  a message or command that failed; the run's output ends with a line naming which. The closing `[notice] session #N`
  line on stderr is never a flag.

The results' headline also says how often the plan shadow rule (gaps tagged low don't restart the clean streak) would
have stopped a review before a planted gap was caught, and how the gaps' severity tags agree with the planted ones.
Each plan item counts the focuses its confirming passes looked at (*Confirm focus by change* tries the pick by what
changed). Runs from before the focus lines are read from the review summary. Follow-on gaps get their own line and
table: how often a revision created them, and whether that revision foresaw them or a later pass caught them. It also says what stopping at the first clean pass would have saved
(passes, tokens, minutes) and lost (catches and other gaps after it), for a call on *Gap review clean streak*.

## Adding material

- A new plan is a `plans/<name>.md` and a `plans/<name>.expect.json`. The bench finds it; nothing is listed in code.
- Keep keywords specific (`bulk_insert`, `migrat`, never `test`), and keep every plan in the app's shape: steps as
  `- [ ]` lines, each with `Done when:`.
- A run records the hash of what the model saw (`repo/` and its plan). On `--score`, a changed plan flags only its own
  runs, a change to `repo/` flags them all, and a keyword change in an `expect.json` flags none.
- A **follow-on gap** has a `trigger`: keywords for a path a revision might take (withdraw-books' `withdrawn_on`
  column). The starting plan doesn't have the gap, so only a pass after that revision can catch it. The trigger is
  matched a line at a time and needs a `fixed`; `triggerHits` and `triggerMisses` hold lines it must and mustn't match.
- After any change, `--check` must pass. It checks every snippet against its line, the plans' shape, each gap's
  keywords, and that `repo/`'s tests pass.
- `--check` also holds each gap's `match` to its own `what` and no other gap's, and keeps it off the starting plan's
  lines (`inPlan: true` allows a quote, as C2's). Optional `hits` and `misses` hold lines a reviewer wrote that must or
  must not match. Read the old runs' gap lines by hand when you widen a `match`.
