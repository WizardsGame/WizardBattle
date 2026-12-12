import sys
import json
from pathlib import Path
from urllib.parse import unquote

for site in map(Path, sys.argv[1:]):
    if not site.is_dir():
        continue
    entries = json.loads((site / "search/search_index.json").read_text())["docs"]
    paths = [p.relative_to(site).as_posix() for p in site.rglob("*")]
    paths.extend(entry["location"] for entry in entries)
    for path in paths:
        if "Задачи" in unquote(path).split("/"):
            raise SystemExit(f"Task note in published site: {path}")
