"""Adapt generated Obsidian notes in memory for MkDocs."""
import os
import posixpath
import re


def on_page_markdown(markdown, *, page, config, **kwargs):
    path = page.file.src_uri
    if not path.startswith("API/"):
        return markdown

    def wiki_link(match):
        target, label = match.groups()
        relative = posixpath.relpath(target + ".md", posixpath.dirname(path))
        return f"[{label}]({relative})"

    markdown = re.sub(r"\[\[(API/[^|\]]+)\|([^\]]+)\]\]", wiki_link, markdown)
    ref = os.getenv("GITHUB_SHA", "main")
    return markdown.replace("](../../../src/", f"]({config.repo_url}/blob/{ref}/src/")
