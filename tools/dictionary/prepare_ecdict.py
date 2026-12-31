"""固定 ECDICT 来源下载；不访问其他词库。Python 3.10+。"""
import argparse
import hashlib
import json
from pathlib import Path
import urllib.request

COMMIT = "39cfb9672c0906b63569e0453c2e6abfb9ab182a"
REPOSITORY = "https://github.com/skywind3000/ECDICT"
FILES = ["stardict.7z", "stardict.py", "lemma.en.txt", "LICENSE", "README.md"]


def sha256(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path("artifacts/dictionary/source"))
    parser.add_argument("--csv", action="store_true", help="仅在压缩包不可用时额外下载 CSV")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    manifest_path = args.output / "source-manifest.json"
    previous = json.loads(manifest_path.read_text("utf-8")) if manifest_path.exists() else {}
    records = []
    for name in FILES + (["ecdict.csv"] if args.csv else []):
        url = f"https://raw.githubusercontent.com/skywind3000/ECDICT/{COMMIT}/{name}"
        target = args.output / name
        known = next((r for r in previous.get("files", []) if r["name"] == name and r["url"] == url), None)
        # 已验证的同版本下载可以复用；不把不明来源的同名文件当成上游数据。
        if not (target.exists() and known and sha256(target) == known["sha256"]):
            print(f"Downloading {name}", flush=True)
            temporary = target.with_suffix(target.suffix + ".download")
            with urllib.request.urlopen(url, timeout=120) as response, temporary.open("wb") as stream:
                while block := response.read(1024 * 1024):
                    stream.write(block)
            temporary.replace(target)
        records.append(dict(name=name, url=url, bytes=target.stat().st_size, sha256=sha256(target)))
        # 每个成功文件即保存，网络中断后可继续而不重复下载大文件。
        manifest_path.write_text(json.dumps(dict(repository=REPOSITORY, commit=COMMIT,
            license="MIT; lemma.en.txt additionally carries its own research/educational use notice",
            files=records), ensure_ascii=False, indent=2) + "\n", "utf-8")
        print(f"Verified {name}: {records[-1]['sha256']}", flush=True)


if __name__ == "__main__":
    main()
