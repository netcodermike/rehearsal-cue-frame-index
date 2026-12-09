# Rehearsal Cue Frame Index

Convert synthetic frame cues into elapsed times and flag clips whose cue ranges overlap.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

Add `--summary` after the input path for a readable terminal report.

## Input and frame timing

Enter a `frameRate` as positive integer `numerator` and `denominator`. Use 24/1 for 24 fps or 24000/1001 for its common fractional counterpart. Give each cue a unique `id`, a `track`, and integers `startFrame` and `endFrame`. The start is included and the end is the first frame after the cue. Up to 500 cues are supported.

Elapsed time is the frame number multiplied by denominator divided by numerator, displayed to the nearest millisecond. Durations are calculated from frame counts before rounding. The report preserves exact frame indexes. It flags overlapping pairs on the same track with their shared frame range. Cues on separate tracks or with only a touching boundary do not conflict.

Use the `gaps` list to find open time between cues on the same track. It merges overlapping or touching cue ranges first. Each gap includes its starting frame, exclusive ending frame, and elapsed duration. Time before a track's first cue or after its final cue is left out.

The example uses invented movement and sound cues.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
