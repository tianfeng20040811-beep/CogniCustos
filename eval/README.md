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
| `kb-12-E.txt`, `kb-12-C.txt`, `kb\` | b: Chinese questions over English materials and back, 12 questions (7 on library E, 5 on library C, each in its own data folder) | `--kb-import`, then `--ask-seq` | line A |
| `evidence\` | e: supporting sentences on three made-up pages | `--reader-evidence` | line B |
| `mail-guess-20.tsv` | tags on mail from unknown senders: 20 mails (8 normal, 6 ads, 6 suspicious), run together with the 14 demo mails. The prompt was written with the 12 mails of `mail-guess-seen.tsv` only | `--eval-mail-guess` | line M |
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

## kb-12-E.txt, kb-12-C.txt and kb\

The two made-up course plans of design 23, 7.3, two pages each, with a text layer: `ABC221_course_plan.pdf` (library E, English) and `XYZ110_课程安排.pdf` (library C, Chinese; its second page has no Latin letters). Both were written with PyMuPDF from the sentences in design 23; `kb\make_kb_pdfs.py` writes them again. The English one is the copy used in the A1 matrix runs (12-10), unchanged. The Chinese one was written again with the same sentences and an open font instead (PyMuPDF's built-in Droid Sans Fallback, Apache 2.0, only the characters used, 16 KB); the first copy had a whole Microsoft font inside and is not in the repository. Its text, compared with white space removed, is the same as the copy used in the A1 matrix runs.

Each library goes in its own fresh data folder (`"UseThunderbird": false`): `--kb-import` that library's PDF, then `--ask-seq` its file. Rows 1, 5, 10 and 11 are also run once with the interface in the other language.

## evidence\

`ABC123_L3.pdf`: three made-up English pages (course ABC123, marked "made-up demo"), the same file as `usability\ABC123_L3.pdf`. Page 1 introduces stacks and queues, page 2 is about stacks (it has "A stack is a last-in, first-out (LIFO) data structure.", "Push adds an item to the top; pop removes the top item." and a sentence hyphenated across two lines), page 3 is about queues.

```
CogniCustos.Sample.exe --reader-evidence eval\evidence\ABC123_L3.pdf <page> explain --model <builtin | Ollama tag>
CogniCustos.Sample.exe --reader-evidence eval\evidence\ABC123_L3.pdf <page> deep --model <builtin | Ollama tag>
```

Each of the three pages with `explain` and `deep`, three runs each (18 runs per model). The output starts with `build :`, `model :` and `time  :` and names files by their file name only. Scoring: how many runs end within 15 seconds; the number of points (N) and of points with a supporting sentence found on the page (K), summed over the runs; and how many shown supporting sentences are not in the page text.
