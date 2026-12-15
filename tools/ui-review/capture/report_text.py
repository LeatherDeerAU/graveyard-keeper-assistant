"""Choose one report locale per CLI invocation, independent of game screenshots."""
import json
from pathlib import Path
import re

HERE = Path(__file__).parent
_RU = json.loads((HERE / "report.ru.json").read_text(encoding="utf-8"))
# Archived jobs predate the English map and may still carry Russian titles.
_EN = {value: key for key, value in _RU.items()}
_language = "en"


def set_language(language):
    global _language
    _language = language


def tr(label):
    return (_RU if _language == "ru" else _EN).get(label, label)


def guide_path(filename):
    return ("docs/ru/" if _language == "ru" else "docs/") + filename


def template(filename):
    return localize((HERE / filename).read_text(encoding="utf-8"))


def localize(source):
    # Only substitute labels in the trusted static template, never captured text.
    return re.sub(r"\{\{([^{}]+)\}\}", lambda m: _language if m[1] == "lang" else tr(m[1]), source)
