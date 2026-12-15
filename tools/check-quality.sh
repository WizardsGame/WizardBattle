#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

usage() {
    echo 'bash tools/check-quality.sh [--all | --changed | --base <commit>]'
    echo 'Сборка всей игры и проверка форматирования C#. По умолчанию — все файлы.'
}

case "${1:---all}" in
    --help|-h) usage; exit 0 ;;
    --all) base=$(git hash-object -t tree /dev/null) ;;
    --changed) base=HEAD ;;
    --base)
        [[ $# == 2 ]] || { usage; exit 2; }
        base=$(git rev-parse --verify --end-of-options "$2^{commit}") ;;
    *) usage; exit 2 ;;
esac
if [[ $# -gt 1 && $1 != --base ]]; then usage; exit 2; fi

tmp=$(mktemp -d)
trap 'rm -f "$tmp/files" "$tmp/new" "$tmp/diagnostics"; rmdir "$tmp"' EXIT
git diff --name-only --diff-filter=ACMRT -z "$base" -- '*.cs' > "$tmp/files"
git ls-files --others --exclude-standard -z -- '*.cs' > "$tmp/new"
mapfile -d '' -t files < "$tmp/files"
mapfile -d '' -t added < "$tmp/new"
files+=("${added[@]}")

export DOTNET_CLI_UI_LANGUAGE=en-US LANGUAGE=C
failed=0
echo 'Сборка и анализ WizardBattle.csproj'
dotnet build WizardBattle.csproj --no-incremental -p:SkipApiDocs=true -p:EnableNETAnalyzers=true 2>&1 | tee "$tmp/diagnostics" || failed=1

echo "Проверка форматирования C# — файлов: ${#files[@]}"
if (( ${#files[@]} )); then
    python3 tools/check-style.py "${files[@]}" 2>&1 | tee -a "$tmp/diagnostics" || failed=1
else
    echo 'Нет C#-файлов для оценки.'
fi
echo 'Количество замечаний по типам и файлам, затем итоги по типам'
awk -v root="$PWD" -f tools/quality-summary.awk "$tmp/diagnostics"
if (( failed )); then
    echo 'Ошибка сборки или запуска проверки. Подробности выше.'
else
    echo 'Проверка завершена. Замечания по стилю не блокируют сборку.'
fi
exit "$failed"
