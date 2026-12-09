# Performance measurements

Measured with `CogniCustos.Sample.exe --measure` on the computer described below. The questions, the lecture text and the searches were all made up for the measurement; no real course material or personal data was used, and the settings were read and not changed.

## Computer

| Item | Value |
|---|---|
| label | pc |
| measured_at | 2026-12-06 05:30 +08:00 |
| app_version | 1.0.0 |
| build | 1.0.0+fa1e5aa366a140c46b2d8ae9a81f0faf4c6b8f64 |
| os | Microsoft Windows 10.0.26300 |
| cpu | Intel(R) Core(TM) i9-14900HX |
| logical_cores | 32 |
| ram_gb | 31.7 |
| gpu | NVIDIA GeForce RTX 4060 Laptop GPU + Intel(R) UHD Graphics |
| power | mains |
| prompt_language | zh |
| runs_per_sentence | 10 |
| model_id | ollama:qwen2.5:3b |
| backend | ollama |
| model_file_mb | 1841 |
| ollama_version | 0.40.19 |
| model_in_vram_percent | 100 |

## Definitions

- **First-token latency (TTFT)**: from the moment the prompt is handed to the local model (for Ollama, before the HTTP request is sent; for the built-in model, before inference is called) until the first non-empty piece of answer text arrives. The prompt is the system prompt a real conversation sends (with the tool list and today's date) plus one fixed question. It does not include the on-device sensitivity check, the consent dialog, knowledge-base retrieval or the program's own planning. Answer content counts; a model's thinking field does not.
- **Cold**: the first request while the model is not in process memory. For Ollama the model is unloaded with `keep_alive: 0` before each cold sample and `/api/ps` is checked before timing; for the built-in model each cold sample runs in a new process of the program, timed from the moment before the model call (process start-up is not included). A cold sample stops at the first piece. The operating system's file cache is not cleared, so the first request after switching the computer on can take longer than the cold figure here; that case is not measured automatically.
- **Warm**: the model is already loaded. One untimed question is asked first; then the five questions are asked in turn (S1, S2, S3, S4, S5, S1, ...) until each has its runs, so the prompt cache does not hold a whole repeated prompt.
- **Statistics**: median = the middle value after sorting (the mean of the middle two for an even count). 90th percentile = nearest rank, the ceil(0.9 x n)-th value after sorting; it is not reported for fewer than 10 valid samples, where the minimum and maximum are given instead. A sample waits at most 120 s; a timeout or error is a failure and is not included in the statistics. A group stops after 3 failures in a row; a row with fewer than 80% of its samples valid is marked `incomplete`.
- **Retrieval response time**: one `SearchAsync(query, 3)` call on the knowledge base, from the call until it returns. The corpus is generated from a fixed seed (made-up lectures on ten topics, one paragraph per page) at two sizes; the table gives the passages actually stored. Each round asks the 20 fixed queries; one round is not timed, then the rounds are timed. The first search after the database is opened again is reported separately. Queries Q15-Q17 describe a topic in other words, so with full-text search no hit is expected for them; Q18-Q20 are unrelated.

The application shows an answer when it is complete, so the full-answer time is what a student waits for.

## First-token latency and full-answer time (ms)

| Model | Backend | State | Question | Valid | Failed | TTFT median | TTFT p90 | TTFT min | TTFT max | Full median | Full p90 | Note |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| ollama:qwen2.5:3b | ollama | cold | S1 | 10 | 0 | 1968 | 1998 | 1935 | 2008 |  |  |  |
| ollama:qwen2.5:3b | ollama | cold | S2 | 10 | 0 | 2109 | 2588 | 1933 | 2876 |  |  |  |
| ollama:qwen2.5:3b | ollama | cold | S3 | 10 | 0 | 1977 | 1989 | 1944 | 2033 |  |  |  |
| ollama:qwen2.5:3b | ollama | cold | S4 | 10 | 0 | 1950 | 1968 | 1939 | 2192 |  |  |  |
| ollama:qwen2.5:3b | ollama | cold | S5 | 10 | 0 | 1955 | 1961 | 1935 | 1979 |  |  |  |
| ollama:qwen2.5:3b | ollama | cold | ALL | 50 | 0 | 1961 | 2192 | 1933 | 2876 |  |  |  |
| ollama:qwen2.5:3b | ollama | warm | S1 | 10 | 0 | 26 | 32 | 24 | 34 | 271 | 282 |  |
| ollama:qwen2.5:3b | ollama | warm | S2 | 10 | 0 | 27 | 28 | 24 | 40 | 533 | 569 |  |
| ollama:qwen2.5:3b | ollama | warm | S3 | 10 | 0 | 27 | 39 | 24 | 39 | 420 | 442 |  |
| ollama:qwen2.5:3b | ollama | warm | S4 | 10 | 0 | 26 | 27 | 24 | 45 | 3093 | 4175 |  |
| ollama:qwen2.5:3b | ollama | warm | S5 | 10 | 0 | 25 | 33 | 24 | 34 | 330 | 434 |  |
| ollama:qwen2.5:3b | ollama | warm | ALL | 50 | 0 | 27 | 34 | 24 | 45 | 422 | 2951 |  |

## Retrieval response time (ms)

| Passages | Search | Samples | Median | p90 | Max | First search after opening | Queries with a hit |
|---|---|---|---|---|---|---|---|
| 200 | keyword | 200 | 1.80 | 3.19 | 12.15 | 37.89 | 14/20 |
| 2000 | keyword | 200 | 4.26 | 5.42 | 7.99 | 7.57 | 14/20 |

`keyword` means full-text search, with no vector search.

## Failures and incomplete rows

None.

## The questions

- S1: 用一句话介绍你能帮我做什么。
- S2: Explain in two sentences what a use case diagram is.
- S3: 帮我在下周三下午两点到四点安排复习数据库。
- S4: 函数依赖和多值依赖有什么区别？举一个例子。
- S5: Add a task: submit the SDLC group report by Friday.

## The searches

- Q01 (corpus): 第三范式 传递依赖
- Q02 (corpus): BCNF candidate key
- Q03 (corpus): 用例图 参与者
- Q04 (corpus): include extend use case
- Q05 (corpus): round robin time quantum
- Q06 (corpus): 上下文切换 寄存器
- Q07 (corpus): 三次握手 SYN
- Q08 (corpus): TIME_WAIT ACK
- Q09 (corpus): 需求追踪矩阵 测试用例
- Q10 (corpus): in-order traversal binary search tree
- Q11 (corpus): matrix organisation project manager
- Q12 (corpus): COCOMO effort lines of code
- Q13 (corpus): mock objects dependencies
- Q14 (corpus): guard condition transition
- Q15 (rephrased): 电脑同时开着好几个软件时谁先用处理器
- Q16 (rephrased): 两台机器开始说话之前要先打招呼吗
- Q17 (rephrased): 怎么知道自己写的小功能没出错
- Q18 (unrelated): 今晚吃什么
- Q19 (unrelated): 明天天气怎么样
- Q20 (unrelated): 推荐一部电影

## Files

`machine.csv` (the computer), `ttft_samples.csv` and `retrieval_samples.csv` (every sample, appended as it was taken; run 0 in the retrieval file is the first search after opening), `ttft_summary.csv` and `retrieval_summary.csv` (computed from the sample files alone; `--measure --summarise <folder>` recomputes them), `storage.csv` (first-level entries the program keeps in each place, with file counts and bytes, named by place, not by path), `progress.log`.
