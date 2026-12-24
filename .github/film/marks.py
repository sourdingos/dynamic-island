"""The marks of what is heard (cut.py reads them), when the scenes were filmed in several runs: of every scene once, those of a later log instead of an earlier one's.
marks.py <out: log.txt> <log of a run> …"""
import re, sys
scenes = {}
for path in sys.argv[2:]:
    held = []
    for line in open(path, encoding='utf-8', errors='replace'):
        held.append(line)
        if m := re.search(r'film: (\w+): \d+ frames', line): scenes[m[1]] = held; held = []
open(sys.argv[1], 'w', encoding='utf-8').writelines(l for s in scenes.values() for l in s)
print({s: sum('click' in l for l in v) for s, v in scenes.items()})
