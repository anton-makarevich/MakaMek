"""Case-insensitive access to the single canonical manifest field entries."""

from __future__ import annotations

MISSING = object()


def find_manifest_fields(manifest: dict, field: str) -> list[tuple[str, object]]:
    lowered = field.lower()
    return [
        (key, value)
        for key, value in manifest.items()
        if isinstance(key, str) and key.lower() == lowered
    ]


def get_manifest_field(manifest: dict, field: str, default=MISSING):
    matches = find_manifest_fields(manifest, field)
    if not matches:
        return default
    if len(matches) > 1:
        keys = ", ".join(repr(key) for key, _ in matches)
        raise ValueError(f"manifest declares conflicting case variants for field {field!r}: {keys}")
    return matches[0][1]


def require_manifest_field(manifest: dict, field: str):
    value = get_manifest_field(manifest, field)
    if value is MISSING:
        raise KeyError(f"manifest field {field!r} is missing")
    return value


def find_duplicate_manifest_fields(manifest: dict) -> list[list[str]]:
    groups: dict[str, list[str]] = {}
    for key in manifest:
        if isinstance(key, str):
            groups.setdefault(key.lower(), []).append(key)
    return [keys for keys in groups.values() if len(keys) > 1]
