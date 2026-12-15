"""初始化工具的格式保真、幂等性和失败处理测试，无网络依赖。"""
import csv
import json
from pathlib import Path
import sqlite3
import tempfile
import unittest
from contextlib import closing

from build_dictionary import FIELDS, build, install, verify
from prepare_ecdict import sha256


class BuilderTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.source = self.root / "source"
        self.source.mkdir()
        self.output = self.root / "result/dictionary.db"
        self.raw = "v. 帮助\n[n] 援助，支持；原始文本\\n"
        with (self.source / "ecdict.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=FIELDS)
            writer.writeheader()
            writer.writerow(dict(word="help", translation=self.raw, exchange="p:helped/i:helping"))
            writer.writerow(dict(word="go", exchange="p:went/d:gone"))
        (self.source / "lemma.en.txt").write_text("; research/education\ngo/100 -> went,gone\n", "utf-8")
        for name in ("LICENSE", "README.md"):
            (self.source / name).write_text("test upstream notice", "utf-8")
        self.manifest = dict(repository="https://github.com/skywind3000/ECDICT", commit="fixture",
            files=[dict(name=p.name, sha256=sha256(p)) for p in self.source.iterdir()])
        self.write_manifest()

    def write_manifest(self):
        (self.source / "source-manifest.json").write_text(json.dumps(self.manifest), "utf-8")

    def tearDown(self):
        self.temp.cleanup()

    def test_preserves_all_fields_raw_text_forms_and_is_idempotent(self):
        info = build(self.source, self.output, True)
        self.assertEqual(2, info["words"])
        with closing(sqlite3.connect(self.output)) as db:
            self.assertEqual(self.raw, db.execute("SELECT translation FROM stardict WHERE word='help'").fetchone()[0])
            self.assertEqual({"go"}, {r[0] for r in db.execute("SELECT lemma FROM llplayer_word_forms WHERE form='went'")})
        before = sha256(self.output)
        build(self.source, self.output, True)
        self.assertEqual(before, sha256(self.output))

    def test_rejects_tampered_source(self):
        (self.source / "ecdict.csv").write_text("changed", "utf-8")
        with self.assertRaisesRegex(ValueError, "SHA256 mismatch"):
            build(self.source, self.output, True)
        self.assertFalse(self.output.exists())

    def test_missing_or_corrupt_database_is_not_created_by_check(self):
        with self.assertRaises(sqlite3.OperationalError):
            verify(self.output)
        self.assertFalse(self.output.exists())
        self.output.parent.mkdir()
        self.output.write_bytes(b"not a sqlite database")
        with self.assertRaises(sqlite3.DatabaseError):
            verify(self.output)

    def test_install_verifies_and_does_not_overwrite_different_database(self):
        build(self.source, self.output, True)
        destination = self.root / "installed/dictionary.db"
        install(self.output, destination)
        before = destination.stat().st_mtime_ns
        install(self.output, destination)
        self.assertEqual(before, destination.stat().st_mtime_ns)
        destination.write_bytes(b"different data")
        with self.assertRaisesRegex(ValueError, "overwrite"):
            install(self.output, destination)

    def test_existing_different_source_is_not_appended(self):
        build(self.source, self.output, True)
        self.manifest["commit"] = "another-version"
        self.write_manifest()
        with self.assertRaisesRegex(ValueError, "different source"):
            build(self.source, self.output, True)


if __name__ == "__main__":
    unittest.main()
