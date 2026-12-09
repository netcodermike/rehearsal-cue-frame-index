"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0, summary=False):
    arguments = [*COMMAND, str(path)]
    if summary:
        arguments.append("--summary")
    result = subprocess.run(arguments, cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    if summary:
        return result.stdout.strip()
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
summary = run(ROOT / "sample.json", summary=True)
assert variant({}, 2), "Expected a clear error for missing input fields"

cues = {row["id"]: row for row in report["cues"]}
assert cues["Move mark"]["start"] == "00:00:00.000" and cues["Move mark"]["end"] == "00:00:03.003"
assert cues["Cross exit"]["start"] == "00:00:02.002"
assert cues["Score pulse"]["end"] == "00:00:04.505" and cues["Score pulse"]["duration"] == "00:00:02.503"
assert [row["id"] for row in report["cues"] if row["overlaps"]] == ["Move mark", "Cross exit"]
assert report["conflicts"] == [{
    "track": "Floor", "first": "Move mark", "second": "Cross exit", "startFrame": 48, "endFrame": 72, "frames": 24,
}]
assert "24 frames" in summary and "24000/1001 fps" in summary
assert "open for 6 frames" in summary
edge = variant({**sample, "cues": [
    {"id": name, "track": "Floor", "startFrame": start, "endFrame": end}
    for name, start, end in [("A", 0, 30), ("B", 5, 25), ("C", 10, 20), ("D", 30, 40)]
]})
assert [(conflict["first"], conflict["second"]) for conflict in edge["conflicts"]] == [
    ("A", "B"), ("A", "C"), ("B", "C"),
]
assert "between" in variant({**sample, "frameRate": {"numerator": 24, "denominator": 0}}, 2)
assert "startFrame" in variant({**sample, "cues": [{**sample["cues"][0], "endFrame": 90}]}, 2)
assert "identify a JSON file" in run(ROOT, 2)
assert edge["gaps"] == []
gaps = variant({**sample, "cues": [
    {"id": name, "track": track, "startFrame": start, "endFrame": end}
    for name, track, start, end in [("Later", "Floor", 35, 40), ("Start", "Floor", 0, 30),
                                    ("Nested", "Floor", 12, 15), ("Cue", "Orchestra", 1, 36)]
]})["gaps"]
assert gaps == [{
    "track": "Floor", "startFrame": 30, "endFrame": 35, "frames": 5,
    "start": "00:00:01.251", "end": "00:00:01.460", "duration": "00:00:00.209",
}]
print("Sample, edge case and invalid input checks passed.")
