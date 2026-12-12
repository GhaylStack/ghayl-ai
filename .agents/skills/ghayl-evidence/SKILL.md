---
name: ghayl-evidence
description: Verify Ghayl AI validation reports, review model or retrieval claims, and prepare a private candidate test receipt tied to exact source and artifact bytes.
---

1. Identify the claim and acceptance criteria before running. Record source SHA, local diff, toolchain, hardware, model and fixture hashes, configuration without secrets, exact command and time. Keep fixed evaluation questions independent of tuning.
2. Separate static inspection, unit tests, mocked UI, live HTTP, retrieval, generated answers and independent factual review. Record attempted, passed, failed, skipped and unrun cases with denominators. Keep interrupted runs. Separate cold and warm timings and inspect cleanup.
3. For generation, use Node 22 or newer from the repository root. Run `node validation/verify_generation_gate.mjs --self-test`. Then replace the sample filenames in `node validation/verify_generation_gate.mjs REPORT.json REVIEW.json` with actual files. Append additional review files if needed. Preserve original bytes. Verify the run, source, model and fixture identities independently. Exit 0 confirms the verifier's checks, 1 blocks the report and 2 indicates an input or usage error.
4. Have an independent reviewer inspect answerable cases against required facts and actual cited sources, plus refusal handling. Document missing evidence, disagreements and limitations. A self-test exercises the verifier only. Never promote model defaults on retrieval results alone.
5. Keep a private receipt with the claim, inputs, command, exit status, measured outcomes, output SHA-256 hashes, reviewer, blockers and next command. Add a new receipt on rerun. Publish only an approved sanitized summary.
