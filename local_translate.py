"""Translate local script lines using portable Argos model packages."""

import json
from pathlib import Path
import re
import sys

import ctranslate2
import sentencepiece


ROOT = Path(__file__).resolve().parent / "dependencies" / "translation" / "models"


def translate(lines, source, target):
    if source == target:
        return lines
    if "en" not in (source, target):
        return translate(translate(lines, source, "en"), "en", target)
    for package in ROOT.glob("*/metadata.json"):
        metadata = json.loads(package.read_text(encoding="utf-8"))
        if (metadata.get("from_code"), metadata.get("to_code")) == (source, target):
            weights = package.parent
            break
    else:
        raise RuntimeError(f"No installed translation weights for {source} to {target}.")
    tokenizer = sentencepiece.SentencePieceProcessor(model_file=str(weights / "sentencepiece.model"))
    translator = ctranslate2.Translator(str(weights / "model"), device="cpu", compute_type="int8", intra_threads=4)
    prefix = metadata.get("target_prefix")
    tokenized = []
    counts = []
    for line in lines:
        count = 0
        sentences = re.split(r"(?<=[.!?؟])\s+|\r?\n+", line.strip()) if line.strip() else []
        for sentence in sentences:
            tokens = tokenizer.encode(sentence, out_type=str)
            for start in range(0, len(tokens), 128):
                tokenized.append(tokens[start:start + 128])
                count += 1
        counts.append(count)
    if not tokenized:
        return [""] * len(lines)
    outputs = translator.translate_batch(
        tokenized, target_prefix=[[prefix]] * len(tokenized) if prefix else None,
        beam_size=4, max_batch_size=512, batch_type="tokens", replace_unknowns=True,
    )
    sentences = []
    for output in outputs:
        tokens = output.hypotheses[0]
        if tokens and tokens[0] == prefix:
            tokens = tokens[1:]
        sentences.append(tokenizer.decode(tokens).strip())
    translated = []
    offset = 0
    for count in counts:
        translated.append(" ".join(sentences[offset:offset + count]))
        offset += count
    return translated


if __name__ == "__main__":
    filename, from_code, to_code = sys.argv[1:]
    inputs = json.loads(Path(filename).read_text(encoding="utf-8"))
    print(json.dumps(translate(inputs, from_code, to_code), ensure_ascii=True))
