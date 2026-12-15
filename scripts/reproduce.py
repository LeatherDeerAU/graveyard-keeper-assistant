"""Read bounded diagnostic metadata and optional numeric budget inputs without extracting attachments."""
import json
import re
import stat
import zipfile
import zlib


def _unique(items):
    result = dict(items)
    if len(result) != len(items):
        raise ValueError("Duplicate JSON field")
    return result


def _validate(rows):
    # Bound the graph before starting the allocator. Repeated demands can
    # share a line, but must agree on which substitutions are possible.
    items, lines, bags = set(), [], set()
    demands = 0
    for index, row in enumerate(rows[1:], 1):
        if len(row) < 5 or row[2] == 0:
            raise ValueError("Invalid budget row")
        kind, key, count, zone, detail = row[:5]
        if kind == 1:
            demands += 1
            if (demands > 64 or demands != index or key > len(lines) or
                    zone > 1 or not 1 <= detail <= len(row) - 5 or not all(row[5:])):
                raise ValueError("Invalid demand")
            accepted = row[5:5 + detail]
            if key == len(lines):
                lines.append(accepted)
            if accepted != lines[key] or len(set(accepted)) != len(accepted):
                raise ValueError("Inconsistent substitutes")
            items.update(accepted)
        elif (kind != 2 or len(row) != 5 or key not in items or detail > 3 or
              (detail == 0 and zone != 0)):
            raise ValueError("Invalid supply")
        elif detail == 3:
            if not zone or (key, zone) in bags:
                raise ValueError("Invalid bag supply")
            bags.add((key, zone))


def read_report(path, *, budget=False):
    if path.stat().st_size > 512 * 1024:
        raise ValueError("Report exceeds 512 KiB")
    with zipfile.ZipFile(path) as archive:
        files = archive.infolist()
        names = {f.filename for f in files}
        if (len(files) != len(names) or not names <= {"report.json", "budget.json"} or
                "report.json" not in names or sum(f.file_size for f in files) > 512 * 1024 or
                any(f.orig_filename != f.filename or stat.S_ISLNK(f.external_attr >> 16) or
                    f.compress_type not in (zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED) or f.flag_bits & 1 for f in files)):
            raise ValueError("Unexpected report structure")
        if budget and "budget.json" not in names:
            raise ValueError("No budget inputs. The player must opt in and have a shared budget.")
        if "budget.json" in names and archive.getinfo("budget.json").file_size > 64 * 1024:
            raise ValueError("Budget exceeds 64 KiB")
        try:
            report = json.loads(archive.read("report.json").decode("utf-8"), object_pairs_hook=_unique)
            data = archive.read("budget.json") if budget else None
        except (RecursionError, zlib.error, NotImplementedError, EOFError) as error:
            raise ValueError("Malformed report") from error
        if not isinstance(report, dict) or type(report.get("schema")) is not int or report["schema"] != 1:
            raise ValueError("Unsupported report schema")
    return report, data


def inputs(path):
    _, data = read_report(path, budget=True)
    if not re.fullmatch(rb'[\[\]0-9, \r\n\t]+', data):
        raise ValueError("Only numeric budget rows are allowed")
    try:
        rows = json.loads(data)
    except RecursionError:
        raise ValueError("Invalid budget depth") from None
    if (not isinstance(rows, list) or not 2 <= len(rows) <= 512 or rows[0] != [1] or
            any(not isinstance(row, list) or len(row) > 69 or
                any(type(n) is not int or n > 2147483647 for n in row) for row in rows)):
        raise ValueError("Unsupported budget version or size")
    _validate(rows)
    return rows


def save(root, name, rows, expected):
    if not re.fullmatch(r"[a-z0-9][a-z0-9-]{0,47}", name):
        raise ValueError("Use lowercase letters, digits and hyphens for the fixture name")
    path = root / "tests/fixtures" / f"budget-{name}.json"
    with path.open("x", encoding="utf-8") as file:
        json.dump({"inputs": rows, "expected": expected}, file)
        file.write("\n")
    print("Review before committing:", path.name)
