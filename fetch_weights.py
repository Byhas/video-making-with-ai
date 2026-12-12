"""Resume pinned local model downloads. No account or API token is required."""

import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
from pathlib import Path
import re
import shutil
import subprocess


ROOT = Path(__file__).resolve().parent / "dependencies"
BASE = "https://huggingface.co/"
MODELS = {
    "sd": [
        ("sd/sd15-q4.gguf", "second-state/stable-diffusion-v1-5-GGUF/resolve/f410809/stable-diffusion-v1-5-pruned-emaonly-Q4_0.gguf"),
    ],
    "writer": [
        ("writer/qwen-q4.gguf", "Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf"),
    ],
    "wan": [
        ("wan/vace-q5.gguf", "moonbox-dev/Wan2.1-VACE-1.3B-GGUF/resolve/main/wan2-1-vace-Q5_K_M.gguf"),
        ("wan/wan-vae.safetensors", "off-grid-ai/Video-Companions-GGUF/resolve/main/wan_2.1_vae.safetensors"),
        ("wan/umt5-q4.gguf", "off-grid-ai/Video-Companions-GGUF/resolve/main/umt5-xxl-encoder-Q4_K_M.gguf"),
    ],
}
CHUNK_SIZE = 64 * 1024 * 1024


def headers(url):
    result = subprocess.run(
        ["curl.exe", "-fsSI", "--max-time", "25", url],
        capture_output=True, text=True, check=True,
    )
    match = re.search(r"^x-linked-size:\s*(\d+)", result.stdout, re.I | re.M)
    digest = re.search(r'^x-linked-etag:\s*"?([0-9a-f]{64})', result.stdout, re.I | re.M)
    if not match or not digest:
        raise RuntimeError("The model host did not report size and SHA-256.")
    return int(match.group(1)), digest.group(1).lower()


def fetch(relative_path, source, workers):
    target = ROOT / relative_path
    target.parent.mkdir(parents=True, exist_ok=True)
    url = BASE + source
    size, digest = headers(url)
    if target.exists() and target.stat().st_size == size:
        with target.open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() == digest:
                print(f"{target.name}: verified", flush=True)
                return
    if shutil.disk_usage(target.parent).free < size * 2:
        raise RuntimeError("Insufficient disk space for model download and assembly.")
    parts = target.parent / (target.name + "." + digest[:12] + ".parts")
    parts.mkdir(exist_ok=True)
    ranges = [(start, min(size, start + CHUNK_SIZE)) for start in range(0, size, CHUNK_SIZE)]

    def download(interval):
        start, stop = interval
        path = parts / str(start)
        if path.exists() and path.stat().st_size == stop - start:
            return path
        # A distinct query prevents HTTP caches from serving a different byte range.
        code = subprocess.check_output(
            ["curl.exe", "-fsSL", "--retry", "2", "--max-time", "180", "--range", f"{start}-{stop - 1}",
             "-o", str(path), "-w", "%{http_code}", f"{url}?download=true&studio_range={start}"],
            text=True,
        )
        if code != "206" or path.stat().st_size != stop - start:
            path.unlink(missing_ok=True)
            raise RuntimeError(f"Incorrect server response for byte range {start}..{stop - 1}.")
        return path

    print(f"{target.name}: {size / 1e9:.2f} GB in {len(ranges)} resumable parts", flush=True)
    with ThreadPoolExecutor(max_workers=workers) as pool:
        paths = []
        for index, part in enumerate(pool.map(download, ranges), 1):
            paths.append(part)
            if index % 4 == 0 or index == len(ranges):
                print(f"{target.name}: {index}/{len(ranges)} parts verified by length", flush=True)

    result = target.with_suffix(target.suffix + ".assemble")
    digest_state = hashlib.sha256()
    with result.open("wb") as stream:
        for path in paths:
            with path.open("rb") as part:
                for block in iter(lambda: part.read(1024 * 1024), b""):
                    stream.write(block)
                    digest_state.update(block)
    if digest_state.hexdigest() != digest:
        raise RuntimeError(f"SHA-256 mismatch for {target.name}.")
    result.replace(target)
    for path in paths:
        path.unlink()
    parts.rmdir()
    print(f"{target.name}: verified SHA-256 {digest}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("models", nargs="+", choices=MODELS)
    parser.add_argument("--workers", type=int, default=6, choices=range(1, 9))
    args = parser.parse_args()
    for name in args.models:
        for path, model in MODELS[name]:
            fetch(path, model, args.workers)
