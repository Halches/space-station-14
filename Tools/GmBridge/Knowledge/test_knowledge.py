import json
from pathlib import Path
import sqlite3
import tempfile
import unittest
from contextlib import closing

from build_knowledge import build, search

ROOT = Path(__file__).resolve().parents[3]
DB = ROOT / 'bin/GmKnowledge/gm.sqlite3'
BASE = 'd9a25037a70223dab98e08d3d9126458415c751a'


class VanillaKnowledgeTests(unittest.TestCase):
    def test_source_index_matches_vanilla_and_has_no_goob_cards(self):
        report = json.loads(DB.with_suffix('.report.json').read_text(encoding='utf-8-sig'))
        self.assertEqual(BASE, report['contentBaseCommit'])
        self.assertGreater(report['counts']['entity'], 10000)
        self.assertEqual(0, report['counts'].get('recipe', 0))
        self.assertGreater(report['counts'].get('command', 0), 100)
        self.assertGreater(report['runtimeEntityCount'], 10000)
        rows = search(DB, 'Crowbar', 'entity', 1)
        self.assertEqual('Crowbar', rows[0]['key'])
        self.assertEqual('runtime_catalog', rows[0]['verification'])

    def test_rebuild_updates_index_with_existing_reader(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            db = root / 'index.sqlite3'
            build(root, {'commands': [], 'contentBaseCommit': BASE}, {'entityIds': []}, [], db)
            with closing(sqlite3.connect(db)) as reader:
                reader.execute('select count(*) from entries').fetchall()
                report = build(root, {'commands': [], 'contentBaseCommit': BASE}, {'entityIds': ['NewRuntimeEntity']}, [], db)
                self.assertEqual(1, report['total'])
                with closing(sqlite3.connect(db)) as check:
                    self.assertEqual([('NewRuntimeEntity',)], check.execute('select key from entries').fetchall())


if __name__ == '__main__':
    unittest.main()
