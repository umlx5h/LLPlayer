"""保留 ECDICT 原表，新增词形索引；可初始化、检查和安装离线词库。"""
import argparse
import csv
from contextlib import closing
import hashlib
import json
import os
from pathlib import Path
import shutil
import sqlite3
import tempfile

from prepare_ecdict import sha256

FIELDS = "word phonetic definition translation pos collins oxford tag bnc frq exchange detail audio".split()
SCHEMA_VERSION = "1"


def connect_readonly(path):
    return sqlite3.connect(Path(path).resolve().as_uri() + "?mode=ro", uri=True)


def verify(path, expected_sha=None):
    if expected_sha and sha256(path) != expected_sha:
        raise ValueError("Database SHA256 mismatch")
    with closing(connect_readonly(path)) as db:
        if db.execute("PRAGMA integrity_check").fetchall() != [("ok",)]:
            raise ValueError("SQLite integrity_check failed")
        columns = {row[1] for row in db.execute("PRAGMA table_info(stardict)")}
        if not set(FIELDS).issubset(columns):
            raise ValueError("Missing ECDICT fields")
        metadata = dict(db.execute("SELECT key,value FROM llplayer_metadata"))
        if metadata["schema_version"] != SCHEMA_VERSION:
            raise ValueError("Unsupported schema version")
        count = db.execute("SELECT count(*) FROM stardict").fetchone()[0]
        forms = db.execute("SELECT count(*) FROM llplayer_word_forms").fetchone()[0]
        if count < 1 or int(metadata["word_count"]) != count:
            raise ValueError("Word count mismatch")
        # 两条方向的索引必须存在，避免只验证表名却遗留全表扫描。
        for sql, value in [
            ("SELECT word FROM stardict WHERE word=? COLLATE NOCASE", "help"),
            ("SELECT lemma FROM llplayer_word_forms WHERE form=? COLLATE NOCASE", "went"),
            ("SELECT form FROM llplayer_word_forms WHERE lemma=? COLLATE NOCASE", "go"),
        ]:
            plan = db.execute("EXPLAIN QUERY PLAN " + sql, (value,)).fetchall()
            if not any("SEARCH" in row[3] for row in plan):
                raise ValueError(f"Missing query index: {plan}")
    return dict(words=count, forms=forms, metadata=metadata)


def validate_sources(source):
    manifest = json.loads((source / "source-manifest.json").read_text("utf-8"))
    if manifest["repository"] != "https://github.com/skywind3000/ECDICT":
        raise ValueError("Only ECDICT is accepted")
    for record in manifest["files"]:
        if Path(record["name"]).name != record["name"]:
            raise ValueError("Unsafe source filename")
        if sha256(source / record["name"]) != record["sha256"]:
            raise ValueError(f"Source SHA256 mismatch: {record['name']}")
    return manifest


def extract_database(source):
    import py7zr
    destination = source / "extracted"
    destination.mkdir(exist_ok=True)
    with py7zr.SevenZipFile(source / "stardict.7z", "r") as archive:
        names = archive.getnames()
        print(f"Archive members: {names}", flush=True)
        # 只提取已检查的数据库文件，不执行上游 Python，不解出任意路径。
        candidates = [n for n in names if Path(n).suffix in (".db", ".sqlite")]
        if not candidates:
            candidates = [n for n in names if n == "stardict.csv"]
        if len(candidates) != 1 or Path(candidates[0]).name != candidates[0] or "\\" in candidates[0]:
            raise ValueError("Expected one flat SQLite database or stardict.csv in stardict.7z")
        archive.extract(path=destination, targets=candidates)
    return destination / candidates[0]


def add_forms(db, lemma_path):
    db.executescript("""
        CREATE TABLE llplayer_word_forms (
            form TEXT COLLATE NOCASE NOT NULL,
            lemma TEXT COLLATE NOCASE NOT NULL,
            kind TEXT NOT NULL, priority INTEGER NOT NULL,
            PRIMARY KEY(form,lemma,kind)
        ) WITHOUT ROWID;
        CREATE INDEX llplayer_forms_lemma ON llplayer_word_forms(lemma COLLATE NOCASE);
    """)
    batch = []

    def add(form, lemma, kind, priority):
        if form and lemma and form.lower() != lemma.lower():
            batch.append((form, lemma, kind, priority))
        if len(batch) >= 20000:
            flush()

    def flush():
        db.executemany("INSERT OR IGNORE INTO llplayer_word_forms VALUES (?,?,?,?)", batch)
        batch.clear()

    # 派生索引只记录关系，不修改任何原始 exchange 或释义。
    for word, exchange in db.execute("SELECT word,exchange FROM stardict WHERE exchange IS NOT NULL AND exchange<>''"):
        for item in exchange.split("/"):
            kind, separator, values = item.partition(":")
            if not separator or kind not in ("0", "p", "d", "i", "3", "r", "t", "s"):
                continue
            for value in values.split(","):
                if kind == "0":
                    add(word, value.strip(), "0", 0)
                else:
                    add(value.strip(), word, kind, 1)
    with lemma_path.open("r", encoding="utf-8-sig") as stream:
        for line in stream:
            if line.startswith(";") or "->" not in line:
                continue
            head, variants = line.split("->", 1)
            lemma = head.strip().split("/", 1)[0]
            for form in variants.strip().split(","):
                add(form.strip(), lemma, "lemma", 2)
    flush()


def build(source, output, use_csv=False):
    manifest = validate_sources(source)
    fingerprint = hashlib.sha256((json.dumps(manifest, sort_keys=True) + SCHEMA_VERSION + str(use_csv)).encode()).hexdigest()
    if output.exists():
        info = verify(output)
        if info["metadata"].get("source_fingerprint") == fingerprint:
            print("Same verified ECDICT version already built; import skipped.", flush=True)
            return info
        raise ValueError("Existing database has a different source; choose a new output path")
    original = source / "ecdict.csv" if use_csv else extract_database(source)
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_suffix(".building.db")
    if temporary.exists():
        temporary.unlink()
    with closing(sqlite3.connect(temporary)) as db:
        if original.suffix.lower() != ".csv":
            with closing(connect_readonly(original)) as upstream:
                upstream.backup(db)
        else:
            # CSV 原字符串逐字段保存，包括换行和所有词义，不做拆分或改写。
            db.execute("CREATE TABLE stardict (" + ",".join(f'\"{f}\" TEXT' for f in FIELDS) + ")")
            with original.open("r", encoding="utf-8-sig", newline="") as stream:
                reader = csv.DictReader(stream)
                if not set(FIELDS).issubset(reader.fieldnames or []):
                    raise ValueError("Missing CSV columns")
                db.executemany("INSERT INTO stardict VALUES (" + ",".join("?" for _ in FIELDS) + ")",
                    ([row[f] for f in FIELDS] for row in reader))
        columns = {row[1] for row in db.execute("PRAGMA table_info(stardict)")}
        if not set(FIELDS).issubset(columns):
            raise ValueError("Unexpected upstream database schema")
        db.execute("CREATE INDEX IF NOT EXISTS llplayer_word_exact ON stardict(word COLLATE NOCASE)")
        print("Building exchange and lemma indexes...", flush=True)
        add_forms(db, source / "lemma.en.txt")
        metadata = dict(schema_version=SCHEMA_VERSION, source_fingerprint=fingerprint,
            source=json.dumps(manifest, ensure_ascii=False), upstream_database_sha256=sha256(original),
            word_count=str(db.execute("SELECT count(*) FROM stardict").fetchone()[0]))
        db.execute("CREATE TABLE llplayer_metadata(key TEXT PRIMARY KEY,value TEXT NOT NULL)")
        db.executemany("INSERT INTO llplayer_metadata VALUES (?,?)", metadata.items())
        db.execute("PRAGMA user_version=1")
        db.commit()
        db.execute("ANALYZE")
        db.commit()
    info = verify(temporary)
    # 写入临时文件并验证后原子替换，半成品不会被播放器读取。
    temporary.replace(output)
    database_manifest = dict(database="dictionary.db", sha256=sha256(output), bytes=output.stat().st_size,
        words=info["words"], forms=info["forms"], source=manifest, schema_version=SCHEMA_VERSION)
    output.with_suffix(".manifest.json").write_text(json.dumps(database_manifest, ensure_ascii=False, indent=2) + "\n", "utf-8")
    for name in ("LICENSE", "lemma.en.txt", "README.md", "source-manifest.json"):
        if name != "lemma.en.txt":
            shutil.copy2(source / name, output.parent / ("ECDICT-" + name))
    notice = "\n".join(line for line in (source / "lemma.en.txt").read_text("utf-8-sig").splitlines() if line.startswith(";"))
    (output.parent / "ECDICT-lemma-NOTICE.txt").write_text(notice + "\n", "utf-8")
    return info


def install(database, destination):
    manifest_path = database.with_suffix(".manifest.json")
    manifest = json.loads(manifest_path.read_text("utf-8"))
    verify(database, manifest["sha256"])
    destination.parent.mkdir(parents=True, exist_ok=True)
    if destination.exists():
        if sha256(destination) == manifest["sha256"]:
            print("Identical installed database; copy skipped.")
            return
        raise ValueError("Refusing to overwrite a different installed dictionary")
    with tempfile.NamedTemporaryFile(dir=destination.parent, delete=False, suffix=".installing") as stream:
        temp = Path(stream.name)
    try:
        shutil.copyfile(database, temp)
        if sha256(temp) != manifest["sha256"]:
            raise ValueError("Installed copy SHA256 mismatch")
        temp.replace(destination)
    finally:
        temp.unlink(missing_ok=True)
    shutil.copy2(manifest_path, destination.with_suffix(".manifest.json"))
    for source in database.parent.glob("ECDICT-*"):
        shutil.copy2(source, destination.parent / source.name)
    print(f"Installed: {destination}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=Path("artifacts/dictionary/source"))
    parser.add_argument("--output", type=Path, default=Path("artifacts/dictionary/dictionary.db"))
    parser.add_argument("--csv", action="store_true", help="仅显式选择时使用 ECDICT CSV 备用数据")
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--install", action="store_true")
    parser.add_argument("--destination", type=Path,
        default=Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "LLPlayer/Dictionary/dictionary.db")
    args = parser.parse_args()
    if args.check:
        manifest = json.loads(args.output.with_suffix(".manifest.json").read_text("utf-8"))
        info = verify(args.output, manifest["sha256"])
    else:
        info = build(args.source, args.output, args.csv)
    print(json.dumps({k: v for k, v in info.items() if k != "metadata"}, ensure_ascii=False), flush=True)
    if args.install:
        install(args.output, args.destination)


if __name__ == "__main__":
    main()
