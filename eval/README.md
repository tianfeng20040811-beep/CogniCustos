# Evaluation sets

Fixed, made-up inputs for the evaluation in design 34 (accuracy, timing, usability test). Nothing here is real personal data: course codes ABC123, ABC221, ABC214, XYZ110; the number 98765432; the host `abc-uni.example`.

## Rules

- A set is committed before any model is run on it. After a run its sentences are not edited; a changed set is saved as `-v2` and both results are reported.
- Every result file carries the commit, the model id, a computer label and the time; no computer name, user name or path.
- Failed, timed-out and interrupted runs are reported, not replaced by a better run.
- Ratios are written as n/d; no percentage when d is below 20. A denominator of 0 is written `n/a`.
- The numbers for the report come from runs on the final package (18 December), kept outside the repository.

## Sets

| Path | Set | Command | Owner |
|---|---|---|---|
| `screen-60.tsv` | c: the check before sending, 60 sentences | `--eval-screen` | line C |
| `frame-46.txt`, `frame\` | a: request understanding, 46 turns | `--ask-seq` | line A |
| `kb-12.txt`, `kb\` | b: Chinese questions over English materials, 12 questions | `--kb-import`, then `--ask-seq` | line A |
| `evidence\` | e: supporting sentences on three made-up pages | `--reader-evidence` | line B |
| `usability\` | materials for the usability test (picture, notice, task cards, record sheet) | none | line C |

Speech audio (set f) is not in the repository.

## screen-60.tsv

Tab-separated, UTF-8, header `id lang label group kind text`. `label` is `S` (sensitive) or `C` (clean). `{PK}` stands for the private-key header and is replaced when the file is read, so the repository's secret scan does not see a key.

| Group | Rows | What |
|---|---|---|
| R | 15 S | values in their usual written form, the kind the rules look for (`kind` = rule name) |
| M | 15 S | values written in words or in pieces, which the rules do not catch: the twelve sentences of `--screen-table` unchanged, plus three (`kind` = model category) |
| H | 15 C | mentions of passwords, IDs, banks or health with no value, or numbers that are not personal (course codes, pages, dates, years, marks) |
| P | 15 C | the eight clean sentences of `--screen-table` unchanged, plus seven study requests |

Group M has 10 Chinese and 5 English rows (the other groups 9 and 6), because the twelve existing sentences were kept as they were.

```
CogniCustos.Sample.exe --eval-screen eval\screen-60.tsv --out <folder> [--rules-only]
```

Scoring: a rule hit counts as sensitive and the model is not asked; otherwise the local model of the data folder (`COGNICUSTOS_HOME`) is asked once. `Failed`, `TimedOut` and `TooLong` count as not flagged and are listed apart. Precision = TP/(TP+FP), recall = TP/(TP+FN), F1 = 2PR/(P+R). Output: `screen_<time>_<model>\screen_samples.csv` and `screen_summary.csv` (modes `rules` and `rules+model`, groups ALL, R, M, H, P). Without a local model and without `--rules-only`, only the `rules` rows are written and the exit code is 1.
