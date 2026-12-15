"""Create or resume a GitHub draft using the already staged files."""
import hashlib
import json
import subprocess
import tempfile

import release


def release_by_tag(repository, tag):
    # A draft's pending tag is resolved through GraphQL, as in gh release upload.
    owner, name = repository.split("/")
    query = """query($owner: String!, $name: String!, $tag: String!) {
      repository(owner: $owner, name: $name) { release(tagName: $tag) { databaseId } }
    }"""
    data = json.loads(subprocess.check_output(["gh", "api", "graphql", "-f", "query=" + query,
                                               "-f", f"owner={owner}", "-f", f"name={name}", "-f", f"tag={tag}"]))
    repo = data["data"]["repository"]
    if repo is None:
        raise ValueError(f"GitHub cannot read releases in {repository}")
    entry = repo["release"]
    if entry is None:
        return None
    release_id = entry["databaseId"]
    if type(release_id) is not int or release_id <= 0:
        raise ValueError("GitHub release is missing its database ID")
    return json.loads(subprocess.check_output(["gh", "api", f"repos/{repository}/releases/{release_id}"]))


def matching_draft(entry, title, notes, prerelease):
    if not entry or entry.get("draft") is not True:
        raise ValueError("Expected an existing unpublished GitHub draft")
    remote_notes = (entry.get("body") or "").rstrip("\n")
    if (entry.get("name"), entry.get("prerelease"), remote_notes) != (title, prerelease, notes):
        raise ValueError("Existing draft has a different title, release notes or prerelease flag")


def remote_digest(repository, asset):
    if asset.get("digest"):
        return asset["digest"]
    # Older uploads may have no digest in the API. Read their bytes without
    # sending any local content or trusting the filename as an identity.
    with tempfile.TemporaryFile() as stream:
        subprocess.run(["gh", "api", f"repos/{repository}/releases/assets/{asset['id']}",
                        "-H", "Accept: application/octet-stream"], stdout=stream, check=True)
        stream.seek(0)
        return "sha256:" + hashlib.file_digest(stream, "sha256").hexdigest()


def missing_assets(repository, draft, expected):
    present = set()
    for asset in draft["assets"]:
        name = asset["name"]
        if name in present or name not in expected:
            raise ValueError(f"Unexpected or duplicate GitHub draft asset: {name}")
        path, digest, size = expected[name]
        if (asset.get("state") != "uploaded" or asset.get("size") != size
                or remote_digest(repository, asset) != digest):
            raise ValueError(f"GitHub draft asset differs from the verified file: {path.name}")
        present.add(name)
    return [path for name, (path, _, _) in expected.items() if name not in present]


def upload(repository, tag, title, notes, assets, prerelease=False):
    expected = {}
    for path in sorted(assets):
        data = path.read_bytes()
        expected[path.name] = (path, "sha256:" + release.sha(data), len(data))
    body = notes.read_text(encoding="utf-8").rstrip("\n")
    draft = release_by_tag(repository, tag)
    if draft is None:
        options = ["--prerelease"] if prerelease else []
        subprocess.run(["gh", "release", "create", tag, "--repo", repository, "--verify-tag", "--draft",
                        "--title", title, "--notes-file", notes, *options], check=True)
        draft = release_by_tag(repository, tag)
    matching_draft(draft, title, body, prerelease)
    pending = missing_assets(repository, draft, expected)
    if pending:
        subprocess.run(["gh", "release", "upload", tag, *pending, "--repo", repository], check=True)
        current = release_by_tag(repository, tag)
        matching_draft(current, title, body, prerelease)
        if current["id"] != draft["id"] or missing_assets(repository, current, expected):
            raise ValueError("GitHub draft upload is incomplete")
        draft = current
    print(f"PASS GitHub draft matches the verified local files: {draft['html_url']}")
