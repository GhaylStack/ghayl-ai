# Arabic speech fixture evaluation

**Current state: Whisper base, small and large-v3-turbo Q5_0 completed the same three Arabic recordings; normalized word error rates were 42.03%, 28.99% and 13.04% respectively.** All three differ from the pinned reference's numerical time expressions; no independent listening audit has been performed. The application still defaults to base. The existing English runtime test is documented separately in [meetings.md](meetings.md).

## Measured base result

The actual run used the unchanged multilingual Whisper base model, one CPU thread and three sequential processes. It completed at 14:17:05 in Asia/Muscat (10:17:05 UTC) on 5 December 2026, with 3/3 outputs, zero execution errors and no temporary directories remaining. The [durable runtime report](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-runtime-validation.json) records exact input/model/CLI fingerprints, timings, scoring rules, and scope.

| Measurement | Edits / reference units | Error rate |
|---|---:|---:|
| Raw CER | 58 / 411 characters | 14.11% |
| Normalized CER | 43 / 396 characters | 10.86% |
| Normalized WER | 29 / 69 words | 42.03% |

The three recordings completed in 6.70, 7.26 and 6.77 seconds respectively, including each local conversion and inference, for 38.34 seconds of input audio. These are measurements on this execution environment, not latency guarantees. Every returned transcript contained differences from its reference. The second differs in place names and numerical expressions: the TSV has departure times 06:30 and 07:30, while base returned 6.37. This compares text with the pinned reference; it does not establish what was actually spoken. Valid JSON and in-range segment offsets do not establish semantic accuracy or timestamp alignment quality. No general Arabic meeting-quality acceptance is claimed.

## Measured model comparison

The pinned small candidate completed the identical recordings at 14:27:15 in Asia/Muscat (10:27:15 UTC), followed by turbo Q5 at 14:54:17 (10:54:17 UTC), on 5 December 2026. The [small runtime report](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-small-runtime-validation.json), [turbo Q5 runtime report](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-turbo-q5-runtime-validation.json) and [comparison report](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-model-comparison.json) preserve the measurements. Twelve checks for each candidate confirm matching audio order/hashes, references, normalization, language, CLI, FFmpeg, thread/processor counts, timeout, decoding options and metric denominators. No run passed the references to inference.

| Measurement | Base | Small | Turbo Q5_0 |
|---|---:|---:|---:|
| Completed recordings / execution errors | 3 / 0 | 3 / 0 | 3 / 0 |
| Raw CER | 58/411 = 14.11% | 47/411 = 11.44% | 32/411 = 7.79% |
| Normalized CER | 43/396 = 10.86% | 32/396 = 8.08% | 15/396 = 3.79% |
| Normalized WER | 29/69 = 42.03% | 20/69 = 28.99% | 9/69 = 13.04% |
| Recorded evaluation elapsed time | 20.75 s | 68.35 s | 344.73 s |
| Sampled peak RSS of evaluator and descendants | Not measured | 760.76 MiB | 816.38 MiB |

Small reduced the word-edit count by 9 on these 69 reference words, a 13.04 percentage-point change in WER. Its output still differs from the reference in words, proper names and numerical expressions: the second recording's reference has departure times 06:30 and 07:30, while small returned 36 and 37. This mismatch remains even though its aggregate edit rate improved. There is no general accuracy acceptance or default-model change.

Turbo Q5 reduced the word-edit count to 9, distributed as 1/15, 8/30 and 0/24 across the three recordings. The third matched after the declared normalization, while punctuation/diacritic differences remained in raw CER. Turbo returned the same numerical expression as small, 36 and 37, differing from the reference's 06:30 and 07:30. These are measured reference-text differences. Without listening to the source recordings, this evaluation cannot distinguish model error from the speaker's reading, reference annotation or number-format differences. The shared mismatch is not proof that the speech itself was misheard. Lower edit rates do not establish spoken-number fidelity or general Arabic meeting accuracy.

Small's per-recording times were 20.93, 24.17 and 23.24 seconds; turbo Q5's were 105.63, 109.26 and 129.80 seconds, all below the unchanged 180-second per-sample inference timeout. Each model ran once, in the order base, small, turbo Q5, with no randomized ordering or repeated timing trials. Small and turbo used the same lightweight process-tree sampler approximately every 100 ms; base had no sampler. The times describe these executions, including conversion and model initialization; they are not a controlled hardware benchmark or a latency guarantee. Turbo's recorded elapsed time was about 5.04 times small's in this limited comparison.

For small, the sampler collected 693 observations and measured a peak process-tree RSS of 797,716,480 bytes (760.76 MiB), with 780,996,608 bytes (744.82 MiB) for the largest observed Whisper process. For turbo Q5, 3,418 observations measured a tree peak of 856,031,232 bytes (816.38 MiB) and a Whisper-process peak of 839,360,512 bytes (800.48 MiB). These are sampled peaks; brief unobserved allocations are possible. The per-process kernel high-water marks observed during execution are recorded separately. Sequential Whisper peaks are not added together. Base had no corresponding memory sampler, so no memory comparison with base is claimed. All owned processes were reaped, and no temporary directories remained.

## Source and fixed selection

The source is the official [`google/fleurs` dataset](https://huggingface.co/datasets/google/fleurs/tree/70bb2e84b976b7e960aa89f1c648e09c59f894dd), configuration `ar_eg`, test split, pinned at `70bb2e84b976b7e960aa89f1c648e09c59f894dd`. The preparation script selects the first three regular WAV members in archive order. It does not select recordings by transcript, speaker, recognition result or measured quality. The selection and artifact hashes were fixed before any inference.

| Recording | Duration | Original bytes | Original format |
|---|---:|---:|---|
| `10019390257075855641.wav` | 8.16 s | 522,298 | 16 kHz, mono, float32 WAV |
| `10035416633083120372.wav` | 14.16 s | 906,298 | 16 kHz, mono, float32 WAV |
| `10080665469720750912.wav` | 16.02 s | 1,025,338 | 16 kHz, mono, float32 WAV |

Total duration is 38.34 seconds. Exact fingerprints and preparation scope are in [the fixture metadata](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/fleurs-ar-fixture-metadata.json). WAV frame counts match the corresponding official TSV rows. The TSV SHA-256 is pinned, and its Git blob SHA-1 also matches the official pinned Hugging Face tree entry. Column meanings are checked against the official dataset loader at `4683b04af03d2d9549064c7d72060a9a94bb6046`; this older loader revision is stated separately from the data revision.

The full archive is 243,532,527 bytes. Preparation requested a prefix and stopped after the third WAV member. The reader consumed 2,068,480 compressed bytes in the recorded preparation; this does not measure transport buffering. **The published full-archive SHA-256 and the final gzip CRC have not been verified locally.** Each extracted WAV has a measured local SHA-256, with no claim that upstream publishes an independent per-WAV checksum. Repeated preparation checks these fixed fingerprints.

## Attribution and licenses

The pinned [FLEURS card](https://huggingface.co/datasets/google/fleurs/blob/70bb2e84b976b7e960aa89f1c648e09c59f894dd/README.md) labels FLEURS **CC-BY-4.0**. Credit: Alexis Conneau, Min Ma, Simran Khanuja, Yu Zhang, Vera Axelrod, Siddharth Dalmia, Jason Riesa, Clara Rivera and Ankur Bapna, *FLEURS: Few-shot Learning Evaluation of Universal Representations of Speech* (2022), [paper](https://arxiv.org/abs/2205.12446). License: [Creative Commons Attribution 4.0](https://creativecommons.org/licenses/by/4.0/).

FLEURS speech is based on FLORES-101 text. Credit: Naman Goyal, Cynthia Gao, Vishrav Chaudhary, Peng-Jen Chen, Guillaume Wenzek, Da Ju, Sanjana Krishnan, Marc’Aurelio Ranzato, Francisco Guzmán and Angela Fan, *The FLORES-101 Evaluation Benchmark for Low-Resource and Multilingual Machine Translation* (2022), [paper](https://aclanthology.org/2022.tacl-1.30/). The original [FLORES-101 README](https://github.com/facebookresearch/flores/blob/172ce452dea2aa81b8164279812116731f7b86a5/README.md) and [LICENSE](https://github.com/facebookresearch/flores/blob/172ce452dea2aa81b8164279812116731f7b86a5/LICENSE) identify **CC-BY-SA-4.0** for that dataset. Retain this upstream text attribution and [license](https://creativecommons.org/licenses/by-sa/4.0/) separately from the FLEURS card's license statement. The application license does not relicense either dataset.

Preparation extracts complete, unedited WAV files and preserves the two official transcript columns unchanged. Evaluation converts a temporary copy from float32 WAV to signed 16-bit PCM with FFmpeg, without changing the sample rate, channel count or frame count. It also applies the explicitly described scoring normalization. No endorsement by the dataset authors, Google, Meta or OpenAI is implied. Audio and reference transcripts are kept in an ignored local diagnostics directory; no audio is committed to this repository.

## Prepare without starting a model

Python's standard library is sufficient for preparation:

```sh
python3 validation/prepare_fleurs_ar.py \
  --directory .data/diagnostics/fleurs-ar
```

The script verifies the pinned metadata sources, streams a bounded gzip/tar prefix, writes only regular WAV files with safe numeric filenames, and creates `manifest.json`. It never uses `extractall` and never launches an audio tool or model. The private directory is mode `0700`; its files are `0600`. An existing file with different bytes fails rather than being overwritten. Per-file, archive-prefix and metadata byte limits are explicit.

## Execute the actual measurement

Run this only when CPU and memory are available for a sequential Whisper process. This command performs real inference; `--help` does not. Set `GHAYL_MEETING_RUNTIME` to the directory prepared by the meeting-runtime installer.

```sh
python3 validation/evaluate_fleurs_ar.py \
  --manifest .data/diagnostics/fleurs-ar/manifest.json \
  --cli "$GHAYL_MEETING_RUNTIME/whisper.cpp-96ec4d9823e9d0211944172da35f9f29134af990/build/bin/whisper-cli" \
  --model "$GHAYL_MEETING_RUNTIME/ggml-base.bin" \
  --ffmpeg /usr/bin/ffmpeg \
  --threads 1 \
  --timeout 180 \
  --output .data/diagnostics/fleurs-ar/whisper-base-ar-report.json
```

The default multilingual Whisper **base** model is unchanged. The evaluator verifies its known SHA-256 and records the actual CLI and FFmpeg hashes. See [model metadata](../../validation/meeting-model-metadata.json) for source revision and model license.

### Optional fixed small-model comparison

The multilingual `ggml-small.bin` candidate has been downloaded from the **same** `ggerganov/whisper.cpp` revision, `5359861c739e955e79d9a303bcbc70fb988958b1`. Its 487,601,967 bytes and SHA-256 `1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b` match the published LFS metadata. [Candidate metadata](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-small-candidate-metadata.json) records that verification. Downloading it does not change the application's default model or establish recognition quality.

After a free CPU slot is available, repeat the command above with only these model/output selections changed:

```sh
python3 validation/evaluate_fleurs_ar.py \
  --manifest .data/diagnostics/fleurs-ar/manifest.json \
  --cli "$GHAYL_MEETING_RUNTIME/whisper.cpp-96ec4d9823e9d0211944172da35f9f29134af990/build/bin/whisper-cli" \
  --model "$GHAYL_MEETING_RUNTIME/ggml-small.bin" \
  --model-variant small \
  --ffmpeg /usr/bin/ffmpeg \
  --threads 1 \
  --timeout 180 \
  --output .data/diagnostics/fleurs-ar/whisper-small-ar-report.json
```

The fixture manifest, original WAV hashes, language, conversion, thread/processor counts, timeout, decoding options, scoring normalization and denominators remain fixed. `--model-variant` only selects the expected model fingerprint and report label; it adds no decoding or prompt options to the native command. The completed comparison above used this command, and the base result remains preserved. Choose a new output filename for any repeat so the original evidence is not overwritten.

Reference text is never passed to Whisper as a prompt, command argument, stdin or inherited environment variable. The native command receives only local model/audio/output paths, Arabic language selection and bounded execution options. `-p 1` is the processor count, not a prompt. Gold text is used only after inference to compute edit distances. Language is explicitly forced to `ar`; this does not measure automatic language detection.

Each recording runs sequentially, with one thread by default, a 30-second conversion timeout and a 180-second inference timeout. The configured inference range is 30–600 seconds. Console and JSON output are limited to 2 MiB each; transcript text is limited to 4,096 characters and 128 segments. Segment offsets must be ordered and within the recording duration, subject to the application's 0.1-second endpoint tolerance. Native processes run without a shell, with a minimal environment, and are killed as a process group on failure or cancellation. Termination waiting has a separate five-second bound. Private conversion/transcript files are deleted after every sample.

The detailed output includes reference text, hypotheses and timestamps and belongs in the ignored diagnostics directory. Its status distinguishes a complete three-recording measurement from errors or an interrupted run. Exit 0 means all three recordings completed; it does not assert an accuracy threshold or general acceptance of the application.

## Prespecified metrics and limits

The evaluator reports three edit-rate measurements:

| Metric | Reference and treatment |
|---|---|
| Raw character error rate (CER) | Official `raw_transcription`; NFC normalization and whitespace collapse only; punctuation retained |
| Normalized CER | Official `transcription`; common normalization below; single spaces count as characters |
| Normalized word error rate (WER) | Same normalized strings, split on whitespace |

Common normalization applies NFKC, removes combining marks and Arabic tatweel, replaces Unicode punctuation with spaces, and collapses whitespace. It does **not** merge Arabic letters such as `ة/ه` or `أ/ا`, map Arabic and Latin digits, stem words, translate text or use another model. These choices were set before inference. Orthographic normalization can remove punctuation differences; raw CER remains available to show them.

Each metric is unit-cost Levenshtein edit distance divided by the number of reference units. Aggregate rates are **micro averages**, summing edit counts and reference units over completed samples. Rates may exceed 1.0 because insertions are possible; the report does not clip them or convert them into a claimed accuracy percentage. Partial runs disclose their attempted/completed/error counts and compute rates only over completed samples.

Three short read-speech recordings establish only a narrow local Arabic speech-path measurement. They do not represent multi-speaker meetings, background noise, names and numbers, all dialects, diarization, long recordings, or general Arabic transcription quality. CLI execution does not exercise HTTP authentication, tenant isolation, Knowledge document persistence, summarization or extraction. Those require the separate meeting API tests. The transcript is still subject to the application's existing document limits, including the 24,000-character source limit for full-document summary and extraction.

## Turbo Q5 candidate: pinned and measured

The same converted-model repository revision, `5359861c739e955e79d9a303bcbc70fb988958b1`, also provides these multilingual large-v3-turbo artifacts. Sizes and expected hashes come from the publisher's pinned [LFS metadata](https://huggingface.co/api/models/ggerganov/whisper.cpp/revision/5359861c739e955e79d9a303bcbc70fb988958b1?blobs=true):

| Artifact | Published bytes | Local state |
|---|---:|---|
| `ggml-large-v3-turbo-q5_0.bin` | 574,041,195 | Download and SHA-256 verified; three-recording measurement completed |
| `ggml-large-v3-turbo-q8_0.bin` | 874,188,075 | Metadata inspected only |
| `ggml-large-v3-turbo.bin` | 1,624,555,275 | Metadata inspected only |

Q5_0's SHA-256 is `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2`. The [candidate metadata](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-turbo-q5-candidate-metadata.json) records download verification, disk headroom and the completed measurement's report. Q5_0 was selected because its file requires the least additional disk among these three published turbo variants. File size does not establish runtime memory or recognition quality.

The [upstream Whisper repository](https://github.com/openai/whisper/blob/86098128c0b4f24f0e2aa2994de830614b474227/README.md) releases code and model weights under MIT, and the pinned [converted-model card](https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/README.md) also declares MIT. The preserved upstream license text and both source references are identified in the candidate metadata. The [pinned whisper.cpp README](https://github.com/ggml-org/whisper.cpp/blob/96ec4d9823e9d0211944172da35f9f29134af990/README.md) supports turbo and integer quantization, but its memory table does not provide a turbo-Q5 CPU figure. The local measurements above come from the actual run; no vendor GPU table is used to predict or generalize them.

The completed run used this fixed comparison command. Any repeat needs a free CPU slot and a fresh output filename:

```sh
python3 validation/evaluate_fleurs_ar.py \
  --manifest .data/diagnostics/fleurs-ar/manifest.json \
  --cli "$GHAYL_MEETING_RUNTIME/whisper.cpp-96ec4d9823e9d0211944172da35f9f29134af990/build/bin/whisper-cli" \
  --model "$GHAYL_MEETING_RUNTIME/ggml-large-v3-turbo-q5_0.bin" \
  --model-variant large-v3-turbo-q5_0 \
  --ffmpeg /usr/bin/ffmpeg \
  --threads 1 \
  --timeout 180 \
  --output .data/diagnostics/fleurs-ar/whisper-turbo-q5-ar-report.json
```

The audio, reference text, language, conversion, decoding options and scoring remain fixed. This is an opt-in evaluator variant; its measured three-recording result does not alter the application's base-model default or establish general meeting quality.
