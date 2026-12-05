#!/usr/bin/env python3
"""Measure a pinned local Whisper model on three prepared Arabic speech files.

This script starts real sequential CPU inference. Preparation and --help do not.
Reference text is used only after inference for scoring; never as an ASR prompt.
"""

from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import selectors
import signal
import subprocess
import tempfile
import time
import unicodedata

from prepare_fleurs_ar import REVISION, SAMPLE_FINGERPRINTS, sha256, tsv_rows, wave_info

MODEL_VARIANTS = {
    "base": {"bytes": 147_951_465, "sha256": "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"},
    "small": {"bytes": 487_601_967, "sha256": "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"},
    "large-v3-turbo-q5_0": {"bytes": 574_041_195, "sha256": "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"},
}
MAX_OUTPUT_BYTES = 2 * 1024 * 1024
MAX_TRANSCRIPT_CHARACTERS = 4096
NORMALIZATION = (
    "NFKC; remove combining marks (Unicode Mn/Me) and Arabic tatweel; replace Unicode "
    "punctuation (P*) with spaces; collapse whitespace. Do not merge Arabic letters, "
    "map Arabic/Latin digits, stem, translate or use a language model. Normalized WER "
    "uses whitespace words; normalized CER includes the remaining single spaces."
)


def file_hash(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def raw_text(value: str) -> str:
    return " ".join(unicodedata.normalize("NFC", value).split())


def normalized_text(value: str) -> str:
    result = []
    for character in unicodedata.normalize("NFKC", value):
        category = unicodedata.category(character)
        if character == "\u0640" or category in ("Mn", "Me"):
            continue
        result.append(" " if category.startswith("P") else character)
    return " ".join("".join(result).split())


def edit_distance(reference, hypothesis) -> int:
    """Unit-cost Levenshtein distance; rates are not clipped to 100%."""
    previous = list(range(len(hypothesis) + 1))
    for row, expected in enumerate(reference, 1):
        current = [row]
        for column, actual in enumerate(hypothesis, 1):
            current.append(min(current[-1] + 1, previous[column] + 1,
                               previous[column - 1] + (expected != actual)))
        previous = current
    return previous[-1]


def metric(reference, hypothesis) -> dict:
    if not reference:
        raise ValueError("A reference metric has zero units")
    edits = edit_distance(reference, hypothesis)
    return {"edits": edits, "reference_units": len(reference), "hypothesis_units": len(hypothesis),
            "rate": edits / len(reference)}


def score(reference: dict, hypothesis: str) -> dict:
    normalized_reference = normalized_text(reference["transcription"])
    normalized_hypothesis = normalized_text(hypothesis)
    return {
        "raw_cer": metric(raw_text(reference["raw_transcription"]), raw_text(hypothesis)),
        "normalized_cer": metric(normalized_reference, normalized_hypothesis),
        "normalized_wer": metric(normalized_reference.split(), normalized_hypothesis.split()),
    }


class ProcessFailure(RuntimeError):
    pass


def run_bounded(arguments: list[str], directory: Path, timeout: int, output: Path,
                output_limit: int) -> dict:
    """No shell, no inherited secrets, bounded output and process-group cleanup."""
    environment = {"PATH": "/usr/bin:/bin", "LANG": "C.UTF-8", "LC_ALL": "C.UTF-8",
                   "OMP_NUM_THREADS": "1", "OPENBLAS_NUM_THREADS": "1", "MKL_NUM_THREADS": "1"}
    started = time.monotonic()
    process = subprocess.Popen(arguments, cwd=directory, env=environment, stdin=subprocess.DEVNULL,
                               stdout=subprocess.PIPE, stderr=subprocess.STDOUT, shell=False,
                               start_new_session=True)
    captured = 0
    output_digest = hashlib.sha256()
    try:
        assert process.stdout is not None
        os.set_blocking(process.stdout.fileno(), False)
        with selectors.DefaultSelector() as events:
            events.register(process.stdout, selectors.EVENT_READ)
            while True:
                if time.monotonic() - started > timeout:
                    raise ProcessFailure("Native process exceeded its configured timeout")
                if output.exists() and (output.is_symlink() or output.stat().st_size > output_limit):
                    raise ProcessFailure("Native output exceeded its byte limit")
                for key, _ in events.select(timeout=0.1):
                    chunk = os.read(key.fd, 65536)
                    if chunk:
                        captured += len(chunk)
                        output_digest.update(chunk)
                        if captured > MAX_OUTPUT_BYTES:
                            raise ProcessFailure("Native console output exceeded its byte limit")
                    else:
                        events.unregister(key.fileobj)
                if process.poll() is not None and not events.get_map():
                    break
        if process.returncode != 0:
            raise ProcessFailure(f"Native process exited with code {process.returncode}")
        if not output.is_file() or output.is_symlink() or not 0 < output.stat().st_size <= output_limit:
            raise ProcessFailure("Native process did not create a bounded regular output file")
        return {"elapsed_seconds": round(time.monotonic() - started, 6), "exit_code": process.returncode,
                "console_bytes": captured, "console_sha256": output_digest.hexdigest()}
    finally:
        # Also terminate any descendant still holding a pipe after its parent exited.
        try:
            os.killpg(process.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired as exc:
            raise ProcessFailure("Native process did not exit within the five-second cleanup grace") from exc
        if process.stdout is not None:
            process.stdout.close()


def parse_transcript(data: bytes, duration: float) -> dict:
    if not 0 < len(data) <= MAX_OUTPUT_BYTES:
        raise ValueError("Whisper JSON exceeds its byte limit")
    root = json.loads(data)
    if not isinstance(root, dict) or not isinstance(root.get("result"), dict) or root["result"].get("language") != "ar":
        raise ValueError("Whisper output does not report the requested Arabic language")
    segments = root.get("transcription")
    if not isinstance(segments, list) or not 1 <= len(segments) <= 128:
        raise ValueError("Whisper output has an invalid segment count")
    cleaned, end, characters = [], 0.0, 0
    for segment in segments:
        if not isinstance(segment, dict) or not isinstance(segment.get("offsets"), dict):
            raise ValueError("Whisper segment has an invalid JSON shape")
        offsets, value = segment.get("offsets", {}), segment.get("text")
        start_ms, end_ms = offsets.get("from"), offsets.get("to")
        if type(start_ms) is not int or type(end_ms) is not int or not isinstance(value, str):
            raise ValueError("Whisper segment has invalid offsets or text")
        # Bound arbitrary JSON integers before converting them to floating point.
        if start_ms < 0 or end_ms < start_ms or end_ms > (duration + 0.1) * 1000:
            raise ValueError("Whisper segment timestamps are outside the recording")
        start, finish = start_ms / 1000.0, end_ms / 1000.0
        if start < 0 or finish < start or start < end - 0.02 or finish > duration + 0.1 or "\0" in value:
            raise ValueError("Whisper segment timestamps are outside the recording")
        value = value.strip()
        characters += len(value)
        if characters > MAX_TRANSCRIPT_CHARACTERS:
            raise ValueError("Whisper transcript exceeds the fixture text limit")
        if value:
            cleaned.append({"start_seconds": start, "end_seconds": min(finish, duration), "text": value})
        end = finish
    if not cleaned:
        raise ValueError("Whisper did not return speech text")
    return {"language": "ar", "text": " ".join(s["text"] for s in cleaned), "segments": cleaned}


def checked_manifest(path: Path) -> tuple[dict, list[tuple[dict, Path]]]:
    if path.is_symlink() or path.stat().st_size > MAX_OUTPUT_BYTES:
        raise ValueError("Manifest must be a bounded regular file")
    manifest = json.loads(path.read_text("utf-8"))
    if not isinstance(manifest, dict) or manifest.get("dataset_revision") != REVISION or manifest.get("sample_count") != 3:
        raise ValueError("Expected the pinned three-sample FLEURS manifest")
    tsv_path = path.parent / "test.tsv"
    if tsv_path.is_symlink() or tsv_path.stat().st_size > MAX_OUTPUT_BYTES:
        raise ValueError("Expected the original pinned TSV")
    rows = tsv_rows(tsv_path.read_bytes())
    samples, used = [], set()
    if not isinstance(manifest.get("samples"), list) or len(manifest["samples"]) != 3:
        raise ValueError("Expected exactly three samples")
    for index, sample in enumerate(manifest["samples"], 1):
        relative = sample.get("file", "")
        if not re.fullmatch(r"audio/[0-9]+\.wav", relative) or relative in used or sample.get("selection_index") != index:
            raise ValueError("Invalid sample path, selection order or duplicate")
        audio = path.parent / relative
        if audio.parent.is_symlink() or audio.is_symlink() or not 0 < audio.stat().st_size <= 8 * 1024 * 1024:
            raise ValueError("Fixture must be a bounded regular WAV file")
        data = audio.read_bytes()
        if sha256(data) != sample.get("sha256") or len(data) != sample.get("bytes"):
            raise ValueError("Sample audio no longer matches its prepared hash")
        if (audio.name, sample["sha256"]) != SAMPLE_FINGERPRINTS[index - 1]:
            raise ValueError("Audio is not the fixed pre-inference three-sample selection")
        expected = rows[audio.name]
        if sample.get("reference") != expected or sha256(expected["transcription"].encode("utf-8")) != sample.get("reference_sha256"):
            raise ValueError("Sample reference differs from the pinned TSV")
        if wave_info(data) != sample.get("audio"):
            raise ValueError("WAV metadata differs from preparation")
        used.add(relative)
        samples.append((sample, audio))
    return manifest, samples


def evaluate(args) -> dict:
    manifest, samples = checked_manifest(args.manifest)
    for tool in (args.cli, args.ffmpeg):
        if not tool.is_absolute() or not tool.is_file() or not os.access(tool, os.X_OK):
            raise ValueError("CLI and FFmpeg must be executable absolute local files")
    model = MODEL_VARIANTS[args.model_variant]
    if not args.model.is_absolute() or not args.model.is_file() or args.model.stat().st_size != model["bytes"] or file_hash(args.model) != model["sha256"]:
        raise ValueError("Model does not match the explicitly selected pinned multilingual Whisper artifact")
    if args.output.exists() or args.output.is_symlink():
        raise ValueError("Report already exists; choose a new output filename")
    results = []
    report = {
        "schema_version": 1, "status": "RUNNING", "started_at_utc": datetime.now(timezone.utc).isoformat(),
        "dataset": "google/fleurs", "dataset_revision": REVISION, "configuration": "ar_eg", "split": "test",
        "manifest_sha256": file_hash(args.manifest), "selection": manifest["selection"],
        "planned_samples": 3, "language": "ar", "language_selection": "explicit; automatic detection is not measured",
        "runtime": {"cli_sha256": file_hash(args.cli), "model_sha256": model["sha256"],
                    "model": f"Whisper {args.model_variant} multilingual", "model_variant": args.model_variant,
                    "ffmpeg_sha256": file_hash(args.ffmpeg),
                    "threads": args.threads, "processors": 1, "timeout_seconds_per_inference": args.timeout,
                    "ffmpeg_timeout_seconds": 30, "cleanup_grace_seconds": 5,
                    "argv_template": ["whisper-cli", "-m", "<pinned-model>", "-f", "<private-audio.wav>",
                                      "-l", "ar", "-t", str(args.threads), "-p", "1", "-oj", "-of", "<private-output>", "-np"]},
        "reference_in_inference_input": False, "gold_policy": "Reference text is used only for post-inference scoring; no initial prompt, prompt file, stdin text or inherited reference-bearing environment is passed to Whisper.",
        "audio_transformation": "Original 16 kHz mono IEEE-float WAV is converted by local FFmpeg to 16 kHz mono PCM signed 16-bit WAV, as in the application's audio path. Frame count is checked unchanged; the private converted copy is deleted.",
        "normalization": NORMALIZATION,
        "raw_cer_definition": "NFC and collapsed whitespace, preserving case and punctuation; reference is official raw_transcription.",
        "normalized_reference_column": "Official transcription (the normalized TSV column), followed by the stated common normalization.",
        "aggregation": "Micro average: sum of edit distances divided by sum of reference units, over completed samples only; rates may exceed 1.0.",
        "attribution": manifest["attribution"], "full_archive_sha256_verified": False,
        "scope_limits": manifest["scope_limits"][:2] + [
            "Three selected read-speech clips cannot establish general Arabic, dialect, meeting, noisy-audio, speaker-separation or long-recording accuracy.",
            "This is a local CLI speech-path measurement; it does not exercise HTTP, authentication, tenant isolation, document persistence, summarization or extraction.",
            "Character/word edit rates measure transcription string differences, not semantic factuality, names or numbers independently.",
            "No quality-pass threshold is inferred from successful process execution."],
        "samples": results,
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with os.fdopen(os.open(args.output, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_NOFOLLOW", 0), 0o600), "w", encoding="utf-8") as output:
        try:
            for sample, audio in samples:
                result = {"file": sample["file"], "sha256": sample["sha256"],
                          "duration_seconds": sample["audio"]["duration_seconds"], "status": "INTERRUPTED"}
                # Count a started attempt even if SIGINT interrupts its native process.
                results.append(result)
                started = time.monotonic()
                try:
                    with tempfile.TemporaryDirectory(prefix="ghayl-fleurs-", dir=args.manifest.parent) as temporary:
                        directory = Path(temporary)
                        directory.chmod(0o700)
                        wave = directory / "audio.wav"
                        conversion = [str(args.ffmpeg), "-nostdin", "-hide_banner", "-loglevel", "error", "-threads", "1",
                                      "-protocol_whitelist", "file", "-format_whitelist", "wav", "-f", "wav", "-i", str(audio),
                                      "-map", "0:a:0", "-vn", "-sn", "-dn", "-map_metadata", "-1", "-ac", "1", "-ar", "16000",
                                      "-c:a", "pcm_s16le", "-fs", str(2 * 1024 * 1024), "-f", "wav", str(wave)]
                        result["conversion"] = run_bounded(conversion, directory, 30, wave, 2 * 1024 * 1024)
                        decoded = wave_info(wave.read_bytes())
                        if decoded["num_samples"] != sample["audio"]["num_samples"] or decoded["bits_per_sample"] != 16:
                            raise ValueError("PCM conversion changed the recording length or output format")
                        prefix = directory / "transcript"
                        arguments = [str(args.cli), "-m", str(args.model), "-f", str(wave), "-l", "ar",
                                     "-t", str(args.threads), "-p", "1", "-oj", "-of", str(prefix), "-np"]
                        result["inference"] = run_bounded(arguments, directory, args.timeout, prefix.with_suffix(".json"), MAX_OUTPUT_BYTES)
                        transcript = parse_transcript(prefix.with_suffix(".json").read_bytes(), decoded["duration_seconds"])
                        result.update({"status": "COMPLETED", "transcript": transcript,
                                       "reference": sample["reference"], "metrics": score(sample["reference"], transcript["text"])})
                except (OSError, ValueError, ProcessFailure, KeyError, TypeError, RecursionError) as exc:
                    result["status"] = "ERROR"
                    result["error"] = {"type": type(exc).__name__, "message": str(exc)[:500]}
                finally:
                    result["elapsed_seconds"] = round(time.monotonic() - started, 6)
                print(json.dumps({"completed_sample": len(results), "status": result["status"], "elapsed_seconds": result["elapsed_seconds"]}), flush=True)
        finally:
            report["finished_at_utc"] = datetime.now(timezone.utc).isoformat()
            report["completed_samples"] = sum(r["status"] == "COMPLETED" for r in results)
            report["errors"] = sum(r["status"] != "COMPLETED" for r in results)
            report["attempted_samples"] = len(results)
            report["status"] = "COMPLETED_MEASUREMENT" if report["completed_samples"] == 3 else "INCOMPLETE_MEASUREMENT"
            successful = [r for r in results if r["status"] == "COMPLETED"]
            report["metrics"] = {}
            for name in ("raw_cer", "normalized_cer", "normalized_wer"):
                edits = sum(r["metrics"][name]["edits"] for r in successful)
                units = sum(r["metrics"][name]["reference_units"] for r in successful)
                report["metrics"][name] = {"edits": edits, "reference_units": units, "rate": edits / units if units else None}
            json.dump(report, output, ensure_ascii=False, indent=2)
            output.write("\n")
    return report


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--cli", required=True, type=Path)
    parser.add_argument("--model", required=True, type=Path)
    parser.add_argument("--model-variant", choices=tuple(MODEL_VARIANTS), default="base",
                        help="Explicit fixed artifact selection; application defaults are not modified")
    parser.add_argument("--ffmpeg", type=Path, default=Path("/usr/bin/ffmpeg"))
    parser.add_argument("--output", required=True, type=Path, help="New private JSON report; includes licensed references and hypotheses")
    parser.add_argument("--threads", type=int, default=1, choices=range(1, 5))
    parser.add_argument("--timeout", type=int, default=180, help="Per-sample inference timeout, 30–600 seconds")
    args = parser.parse_args()
    if not 30 <= args.timeout <= 600:
        parser.error("--timeout must be between 30 and 600 seconds")
    for name in ("manifest", "cli", "model", "ffmpeg", "output"):
        setattr(args, name, getattr(args, name).absolute())
    try:
        report = evaluate(args)
    except (OSError, ValueError, KeyError, TypeError) as exc:
        parser.exit(1, f"Evaluation failed before completion: {exc}\n")
    print(json.dumps({"status": report["status"], "completed": report["completed_samples"],
                      "errors": report["errors"], "metrics": report["metrics"]}))
    return 0 if report["completed_samples"] == 3 else 1


if __name__ == "__main__":
    raise SystemExit(main())
