#!/usr/bin/env bash
set -euo pipefail

case "$GITHUB_REF_NAME" in
  main|dev) ;;
  *) exit 1 ;;
esac

git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
if git show-ref --verify --quiet refs/remotes/origin/gh-pages; then
  git branch gh-pages origin/gh-pages
fi

mike deploy "$GITHUB_REF_NAME"
# Keep the root usable even when dev is published first.
if git cat-file -e gh-pages:main/index.html 2>/dev/null; then
  mike set-default main
else
  mike set-default dev
fi

mkdir pages
git archive gh-pages | tar -x -C pages
python tools/check_docs.py pages/*
git push origin gh-pages
