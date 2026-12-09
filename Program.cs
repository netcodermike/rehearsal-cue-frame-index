using System.Text.Json;

try
{
    if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--summary")
        throw new ArgumentException("Usage: dotnet App.dll input.json [--summary]");
    string path = Path.GetFullPath(args[0]);
    if (Directory.Exists(path))
        throw new ArgumentException("The input path must identify a JSON file.");
    using var data = JsonDocument.Parse(File.ReadAllText(path));
    var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    object report = Analyze(data.RootElement);
    if (args.Length == 2)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string line in Summary(JsonSerializer.SerializeToElement(report, options)))
            Console.WriteLine(line);
    }
    else
    {
        Console.WriteLine(JsonSerializer.Serialize(report, options));
    }
    return 0;
}
catch (Exception error) when (error is IOException or JsonException or FormatException
                               or ArgumentException or InvalidOperationException
                               or KeyNotFoundException or ArithmeticException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}

static string RequiredText(JsonElement item, string property)
{
    string? value = item.GetProperty(property).GetString();
    if (string.IsNullOrWhiteSpace(value))
        throw new ArgumentException($"{property} needs a value.");
    return value;
}

static object Analyze(JsonElement input)
{
    JsonElement rate = input.GetProperty("frameRate");
    int numerator = rate.GetProperty("numerator").GetInt32();
    int denominator = rate.GetProperty("denominator").GetInt32();
    if (numerator is < 1 or > 1_000_000 || denominator is < 1 or > 1_000_000)
        throw new ArgumentException("Frame rate terms must be integers between 1 and 1,000,000.");
    string At(long frame) => AsElapsed(frame, numerator, denominator);
    var ids = new HashSet<string>(StringComparer.Ordinal);
    var cues = new List<Cue>();
    foreach (JsonElement row in input.GetProperty("cues").EnumerateArray())
    {
        if (cues.Count == 500)
            throw new ArgumentException("Use at most 500 cues per run.");
        string id = RequiredText(row, "id");
        string track = RequiredText(row, "track");
        if (!ids.Add(id))
            throw new ArgumentException($"Duplicate cue: {id}.");
        long start = row.GetProperty("startFrame").GetInt64();
        long end = row.GetProperty("endFrame").GetInt64();
        if (start < 0 || end <= start || end > 1_000_000_000)
            throw new ArgumentException($"Cue {id} needs 0 <= startFrame < endFrame <= 1,000,000,000.");
        cues.Add(new Cue(id, track, start, end));
    }

    var conflicts = new List<object>();
    var gaps = new List<object>();
    var affected = new HashSet<string>(StringComparer.Ordinal);
    foreach (var track in cues.GroupBy(cue => cue.Track, StringComparer.Ordinal))
    {
        Cue[] sequence = track.OrderBy(cue => cue.Start).ThenBy(cue => cue.End)
            .ThenBy(cue => cue.Id, StringComparer.Ordinal).ToArray();
        long coveredUntil = sequence[0].End;
        foreach (Cue cue in sequence.Skip(1))
        {
            if (cue.Start > coveredUntil)
                gaps.Add(new { Track = track.Key, StartFrame = coveredUntil, EndFrame = cue.Start,
                    Frames = cue.Start - coveredUntil, Start = At(coveredUntil), End = At(cue.Start),
                    Duration = At(cue.Start - coveredUntil) });
            coveredUntil = Math.Max(coveredUntil, cue.End);
        }
        for (int left = 0; left < sequence.Length; left++)
        {
            Cue first = sequence[left];
            for (int right = left + 1; right < sequence.Length && sequence[right].Start < first.End; right++)
            {
                Cue second = sequence[right];
                long end = Math.Min(first.End, second.End);
                affected.Add(first.Id);
                affected.Add(second.Id);
                conflicts.Add(new { Track = track.Key, First = first.Id, Second = second.Id,
                    StartFrame = second.Start, EndFrame = end, Frames = end - second.Start });
            }
        }
    }
    var index = cues.OrderBy(cue => cue.Start).ThenBy(cue => cue.Id, StringComparer.Ordinal)
        .Select(cue => new { cue.Id, cue.Track, StartFrame = cue.Start, EndFrame = cue.End, Start = At(cue.Start),
            End = At(cue.End), Duration = At(cue.End - cue.Start), Overlaps = affected.Contains(cue.Id) });
    return new { FrameRate = new { Numerator = numerator, Denominator = denominator }, Cues = index,
        Conflicts = conflicts, Gaps = gaps };
}

static string AsElapsed(long frame, int numerator, int denominator)
{
    long milliseconds = (long)Math.Round(frame * (decimal)denominator * 1000 / numerator, MidpointRounding.AwayFromZero);
    return $"{milliseconds / 3_600_000:D2}:{milliseconds / 60_000 % 60:D2}:{milliseconds / 1_000 % 60:D2}.{milliseconds % 1000:D3}";
}

static IEnumerable<string> Summary(JsonElement report)
{
    JsonElement rate = report.GetProperty("frameRate");
    yield return $"{rate.GetProperty("numerator")}/{rate.GetProperty("denominator")} fps | elapsed to the nearest millisecond";
    foreach (JsonElement row in report.GetProperty("cues").EnumerateArray())
    {
        string flag = row.GetProperty("overlaps").GetBoolean() ? " | overlaps" : "";
        yield return $"{row.GetProperty("start")} - {row.GetProperty("end")} | {row.GetProperty("track")} | {row.GetProperty("id")}{flag}";
    }
    foreach (JsonElement row in report.GetProperty("conflicts").EnumerateArray())
        yield return $"{row.GetProperty("track")} | {row.GetProperty("first")} / {row.GetProperty("second")} share {row.GetProperty("frames")} frames";
    foreach (JsonElement row in report.GetProperty("gaps").EnumerateArray())
        yield return $"{row.GetProperty("track")} | {row.GetProperty("start")} - {row.GetProperty("end")} | open for {row.GetProperty("frames")} frames";
}

record Cue(string Id, string Track, long Start, long End);
