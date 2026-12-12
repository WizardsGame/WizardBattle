"""Publish a compact Actions summary and a complete downloadable Markdown report."""
import os
import re
import sys
from pathlib import Path

directory = Path(sys.argv[1])
log = directory / "quality.log"
lines = log.read_text(errors="replace").splitlines() if log.exists() else []
score = next((s for s in lines if s.startswith("Чистота кода — ")), "Оценка недоступна")
status = {"success": "завершена", "failure": "ошибка сборки или проверки"}.get(
    os.getenv("CHECK_RESULT"), "не завершена"
)
diagnostics = {"error": [], "warning": []}
pattern = re.compile(r"^(.+?): (error|warning) ([A-Za-z]+\d+|WHITESPACE): (.*)$")
for line in dict.fromkeys(lines):  # MSBuild repeats diagnostics after the build.
    match = pattern.match(line)
    if not match:
        continue
    location, level, code, message = match.groups()
    location = location.removeprefix(str(Path.cwd()) + os.sep)
    diagnostics[level].append((location, code, message))


def cell(value):
    return "`" + value.replace("`", "'").replace("|", r"\|") + "`"


def report(compact):
    branch = os.getenv("GITHUB_HEAD_REF") or os.getenv("GITHUB_REF_NAME", "")
    rows = ["## Проверка C#", "", f"**{score}**", "",
            f"Ветка {cell(branch)} · Коммит {cell(os.getenv('GITHUB_SHA', '')[:12])}",
            "", f"Проверка — {status}. Цель по стилю — выше 14/20.", "",
            f"**Ошибки — {len(diagnostics['error'])} · Предупреждения — {len(diagnostics['warning'])}**"]
    for level, title in (("error", "Ошибки"), ("warning", "Предупреждения")):
        items = diagnostics[level]
        if not items:
            continue
        rows.extend(["", f"### {title}", "", "| Файл и позиция | Код | Описание |", "|---|---|---|"])
        for item in (items[:50] if compact else items):
            rows.append("| " + " | ".join(cell(v[:500] if compact else v) for v in item) + " |")
        if compact and len(items) > 50:
            rows.append(f"\nПоказаны первые 50 из {len(items)}.")
    rows.extend(["", "Полный отчёт и журнал доступны в разделе Artifacts этого запуска.", ""])
    return "\n".join(rows)


(directory / "quality.md").write_text(report(False), encoding="utf-8")
with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
    summary.write(report(True))
