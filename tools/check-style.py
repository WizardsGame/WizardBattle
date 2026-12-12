"""Measure formatting on disposable copies so tabs and spaces can coexist."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile


def check(files):
    lines = set()
    issues = set()
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp).resolve()
        shutil.copyfile(".editorconfig", root / ".editorconfig")
        for name in files:
            dest = root / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            data = Path(name).read_text(encoding="utf-8-sig")
            normalized = []
            for number, line in enumerate(data.split("\n"), 1):
                key = (name, number)
                if line.strip():
                    lines.add(key)
                if line.endswith(" "):
                    print(f"{name}:{number}: warning STYLE001: trailing whitespace.")
                    issues.add(key)
                # Compare indentation at four-column tab stops, without rewriting sources.
                line = re.sub(r"^[ \t]+", lambda m: m[0].expandtabs(4), line.rstrip(" \t"))
                normalized.append(re.sub(r"(?<=\S)\t+", " ", line))
            dest.write_text("\n".join(normalized), encoding="utf-8")

        result = subprocess.run(
            ["dotnet", "format", "whitespace", ".", "--folder", "--verify-no-changes"],
            cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
        )
        parsed = False
        for line in result.stdout.splitlines():
            line = line.replace(str(root) + os.sep, "")
            match = re.match(r"^(.+\.cs)\((\d+),\d+\): error WHITESPACE:", line)
            if match:
                parsed = True
                issues.add((match[1], int(match[2])))
                line = line.replace("error WHITESPACE:", "warning WHITESPACE:")
            print(line)
        if result.returncode and not (result.returncode == 2 and parsed):
            raise SystemExit(result.returncode)

    total = len(lines | issues)
    score = 20 * (total - len(issues)) // total if total else 20
    message = f"Чистота кода — {score}/20. Строк с замечаниями: {len(issues)} из {total}."
    print(message)
    if os.getenv("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
            print(message, file=summary)
    if score <= 14:
        prefix = "::warning::" if os.getenv("GITHUB_ACTIONS") else "Предупреждение: "
        print(prefix + message + " Цель — выше 14/20.")


if __name__ == "__main__":
    check(sys.argv[1:])
