using System.Globalization;
using System.Text;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>One call an episode run made: a character's picture, or one attempt of one take (owner brief of 30 Nov 2026, BRD-271).</summary>
public sealed class EpisodeCall
{
    /// <summary>The run.</summary>
    public Guid EpisodeRunId { get; set; }

    /// <summary>The call's place in the run, from 1.</summary>
    public int CallIndex { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The job the call ran as; its record is that job's generation-log row.</summary>
    public Guid JobId { get; set; }

    /// <summary><c>picture</c>, <c>video</c> or <c>voice</c>.</summary>
    public string Kind { get; set; } = "video";

    /// <summary>The take, for a video call.</summary>
    public int? TakeIndex { get; set; }

    /// <summary>Which attempt of the take (1 or 2).</summary>
    public int Attempt { get; set; } = 1;

    /// <summary>What the call made, in words: "Meera's picture" or "shots 3, 4".</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>When the call was listed.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>The step of a local episode this call made, e.g. <c>char:Meera</c>, <c>voice:3</c>, <c>shotpic:3</c>, <c>clip:3:1</c>; null for a paid call.</summary>
    public string? StepKey { get; set; }

    /// <summary>The file the call made (a picture, a clip part or a voice line), or null while it has none: a step with a file is finished.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>The model, for a call that is not a job (a spoken line keeps its own record here).</summary>
    public string? ModelId { get; set; }

    /// <summary>When the request went (a spoken line).</summary>
    public DateTime? SentUtc { get; set; }

    /// <summary>When the answer came (a spoken line).</summary>
    public DateTime? ReceivedUtc { get; set; }

    /// <summary>The time taken in milliseconds (a spoken line).</summary>
    public long? DurationMs { get; set; }

    /// <summary>The most memory the Mac used while the call ran, in gigabytes (a spoken line).</summary>
    public decimal? PeakMemoryGb { get; set; }

    /// <summary>The outcome of a call that is not a job: <c>succeeded</c>, <c>failed</c>, <c>cancelled</c>.</summary>
    public string? Outcome { get; set; }

    /// <summary>The plain reason a call failed (a spoken line).</summary>
    public string? Note { get; set; }

    /// <summary>The seconds of speech a spoken line came to; the shot is at least that long.</summary>
    public decimal? AudioSeconds { get; set; }
}

/// <summary>One row of the table of calls: the call and its record (BRD-269, BRD-271, BRD-272).</summary>
public sealed class EpisodeCallRow
{
    /// <summary>The call's place, from 1.</summary>
    public int Index { get; set; }

    /// <summary><c>picture</c>, <c>video</c> or <c>voice</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>What the call made.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The step of a local episode the call made (<c>voice:3</c>, <c>clip:3:1</c>), or null; the run card finds a shot's speech check by it.</summary>
    public string? StepKey { get; set; }

    /// <summary>The attempt.</summary>
    public int Attempt { get; set; }

    /// <summary>The model.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The price shown before sending.</summary>
    public decimal? PriceShownUsd { get; set; }

    /// <summary>The price paid (0 for Local), or null when the call has not ended or failed.</summary>
    public decimal? PricePaidUsd { get; set; }

    /// <summary>The balance before.</summary>
    public decimal? BalanceBeforeUsd { get; set; }

    /// <summary>The balance after.</summary>
    public decimal? BalanceAfterUsd { get; set; }

    /// <summary>How much the balance went down (before minus after), or null.</summary>
    public decimal? BalanceDropUsd => BalanceBeforeUsd is { } vBefore && BalanceAfterUsd is { } vAfter ? vBefore - vAfter : null;

    /// <summary>When the request went.</summary>
    public DateTime? RequestSentUtc { get; set; }

    /// <summary>When the answer came.</summary>
    public DateTime? AnswerReceivedUtc { get; set; }

    /// <summary>The time taken in milliseconds.</summary>
    public long? TimeTakenMs { get; set; }

    /// <summary>The most memory the Mac used while a local ComfyUI call ran, in gigabytes; null for any other call.</summary>
    public decimal? PeakMemoryGb { get; set; }

    /// <summary><c>succeeded</c>, <c>failed</c>, <c>blocked</c>, <c>cancelled</c>, or <c>working</c> while it runs.</summary>
    public string Outcome { get; set; } = "working";

    /// <summary>The provider's failure text, or null.</summary>
    public string? Note { get; set; }
}

/// <summary>The totals under the table of calls (BRD-271).</summary>
public sealed class EpisodeCallTotals
{
    /// <summary>How many calls.</summary>
    public int Calls { get; set; }

    /// <summary>How many failed.</summary>
    public int Failed { get; set; }

    /// <summary>The prices shown, added up.</summary>
    public decimal PriceShownUsd { get; set; }

    /// <summary>The prices paid, added up.</summary>
    public decimal PricePaidUsd { get; set; }

    /// <summary>How much the provider's balance went down over the calls that read it, or null when none did.</summary>
    public decimal? BalanceDropUsd { get; set; }

    /// <summary>The balance before the first call that read one.</summary>
    public decimal? FirstBalanceUsd { get; set; }

    /// <summary>The balance after the last call that read one.</summary>
    public decimal? LastBalanceUsd { get; set; }

    /// <summary>When the first request went.</summary>
    public DateTime? FirstRequestUtc { get; set; }

    /// <summary>When the finished file was written, or null while it is not.</summary>
    public DateTime? FinishedFileUtc { get; set; }

    /// <summary>From the first request to the finished file, in seconds.</summary>
    public double? SpanSeconds => FirstRequestUtc is { } vFirst && FinishedFileUtc is { } vDone ? (vDone - vFirst).TotalSeconds : null;

    /// <summary>The longest call's time in milliseconds.</summary>
    public long? LongestMs { get; set; }

    /// <summary>The longest call's label.</summary>
    public string? LongestLabel { get; set; }

    /// <summary>The shortest call's time in milliseconds.</summary>
    public long? ShortestMs { get; set; }

    /// <summary>The average call's time in milliseconds.</summary>
    public long? AverageMs { get; set; }
}

/// <summary>The table of every call of an episode run, its totals and its .csv form (BRD-271, BRD-274).</summary>
public static class EpisodeCallTable
{
    /// <summary>Joins the run's calls with their records.</summary>
    /// <param name="aCalls">The calls, in order.</param>
    /// <param name="aRecords">The generation-log rows of their jobs (the newest per job wins).</param>
    /// <param name="aJobs">The jobs of calls still in flight (no record yet): their price shown, balance before and sent time show at once.</param>
    /// <returns>The rows.</returns>
    public static List<EpisodeCallRow> Rows(IReadOnlyList<EpisodeCall> aCalls, IReadOnlyList<GenerationLogEntry> aRecords, IReadOnlyList<GenerationJob>? aJobs = null)
    {
        var vJobs = (aJobs ?? Array.Empty<GenerationJob>()).ToDictionary(aJob => aJob.JobId);
        var vByJob = new Dictionary<Guid, GenerationLogEntry>();
        foreach (var vRecord in aRecords.OrderBy(aRecord => aRecord.CreatedUtc))
        {
            vByJob[vRecord.JobId] = vRecord;
        }

        var vRows = new List<EpisodeCallRow>();
        foreach (var vCall in aCalls.OrderBy(aCall => aCall.CallIndex))
        {
            var vRow = new EpisodeCallRow { Index = vCall.CallIndex, Kind = vCall.Kind, Label = vCall.Label, StepKey = vCall.StepKey, Attempt = vCall.Attempt };
            if (vCall.JobId == Guid.Empty)
            {
                // A call that is not a job keeps its own record on its row (price 0, memory of the Mac): a spoken line from the
                // Local voice, or a film shot (BRD-287), which keeps its own record here.
                vRow.ModelId = vCall.ModelId ?? string.Empty;
                vRow.PriceShownUsd = 0m;
                vRow.PricePaidUsd = vCall.Outcome == "succeeded" ? 0m : null;
                vRow.RequestSentUtc = vCall.SentUtc;
                vRow.AnswerReceivedUtc = vCall.ReceivedUtc;
                vRow.TimeTakenMs = vCall.DurationMs;
                vRow.PeakMemoryGb = vCall.PeakMemoryGb;
                vRow.Outcome = vCall.Outcome ?? "working";
                vRow.Note = vCall.Note;
            }
            else if (vByJob.TryGetValue(vCall.JobId, out var vRecord))
            {
                vRow.ModelId = vRecord.ModelId;
                vRow.PriceShownUsd = vRecord.CostEstimate;
                vRow.PricePaidUsd = vRecord.ActualCost;
                vRow.BalanceBeforeUsd = vRecord.BalanceBeforeUsd;
                vRow.BalanceAfterUsd = vRecord.BalanceAfterUsd;
                vRow.RequestSentUtc = vRecord.RequestSentUtc;
                vRow.AnswerReceivedUtc = vRecord.AnswerReceivedUtc;
                vRow.TimeTakenMs = vRecord.DurationMs;
                vRow.PeakMemoryGb = vRecord.PeakMemoryGb;
                vRow.Outcome = vRecord.Outcome;
                vRow.Note = vRecord.FailureMessage;
            }
            else if (vJobs.TryGetValue(vCall.JobId, out var vJob))
            {
                vRow.ModelId = vJob.ModelId;
                vRow.PriceShownUsd = vJob.CostEstimate;
                vRow.BalanceBeforeUsd = vJob.BalanceBeforeUsd;
                vRow.RequestSentUtc = vJob.StartedUtc;
            }

            vRows.Add(vRow);
        }

        return vRows;
    }

    /// <summary>The totals of the rows.</summary>
    /// <param name="aRows">The rows.</param>
    /// <param name="aFinishedFileUtc">When the finished file was written, or null.</param>
    /// <returns>The totals.</returns>
    public static EpisodeCallTotals Totals(IReadOnlyList<EpisodeCallRow> aRows, DateTime? aFinishedFileUtc)
    {
        var vTimed = aRows.Where(aRow => aRow.TimeTakenMs is not null).ToList();
        var vLongest = vTimed.OrderByDescending(aRow => aRow.TimeTakenMs).FirstOrDefault();
        var vWithBalance = aRows.Where(aRow => aRow.BalanceBeforeUsd is not null && aRow.BalanceAfterUsd is not null).OrderBy(aRow => aRow.RequestSentUtc).ToList();
        return new EpisodeCallTotals
        {
            Calls = aRows.Count,
            Failed = aRows.Count(aRow => aRow.Outcome is "failed" or "blocked"),
            PriceShownUsd = aRows.Sum(aRow => aRow.PriceShownUsd ?? 0m),
            PricePaidUsd = aRows.Sum(aRow => aRow.PricePaidUsd ?? 0m),
            BalanceDropUsd = vWithBalance.Count == 0 ? null : vWithBalance.Sum(aRow => aRow.BalanceDropUsd ?? 0m),
            FirstBalanceUsd = vWithBalance.FirstOrDefault()?.BalanceBeforeUsd,
            LastBalanceUsd = vWithBalance.LastOrDefault()?.BalanceAfterUsd,
            FirstRequestUtc = aRows.Where(aRow => aRow.RequestSentUtc is not null).Select(aRow => aRow.RequestSentUtc).Min(),
            FinishedFileUtc = aFinishedFileUtc,
            LongestMs = vLongest?.TimeTakenMs,
            LongestLabel = vLongest is null ? null : $"call {vLongest.Index} ({vLongest.Label})",
            ShortestMs = vTimed.Count == 0 ? null : vTimed.Min(aRow => aRow.TimeTakenMs),
            AverageMs = vTimed.Count == 0 ? null : (long)vTimed.Average(aRow => aRow.TimeTakenMs!.Value)
        };
    }

    /// <summary>The .csv written beside the MP4: one line per call, then the totals (times in this Mac's local time).</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aRows">The rows.</param>
    /// <param name="aTotals">The totals.</param>
    /// <param name="aProvider">The provider's name for the balance columns.</param>
    /// <returns>The text.</returns>
    public static string ToCsv(EpisodeRun aRun, IReadOnlyList<EpisodeCallRow> aRows, EpisodeCallTotals aTotals, string aProvider)
    {
        var vText = new StringBuilder();
        vText.AppendLine(string.Join(',', "Call", "Kind", "What", "Attempt", "Model", "Price shown USD", "Price paid USD",
            $"{aProvider} balance before USD", $"{aProvider} balance after USD", "Balance change USD",
            "Request sent", "Answer received", "Time taken s", "Outcome", "Note", "Peak memory GB"));
        foreach (var vRow in aRows)
        {
            vText.AppendLine(string.Join(',',
                vRow.Index.ToString(CultureInfo.InvariantCulture),
                vRow.Kind,
                Cell(vRow.Label),
                vRow.Attempt.ToString(CultureInfo.InvariantCulture),
                Cell(vRow.ModelId),
                Money(vRow.PriceShownUsd),
                Money(vRow.PricePaidUsd),
                Money(vRow.BalanceBeforeUsd),
                Money(vRow.BalanceAfterUsd),
                vRow.BalanceDropUsd is { } vDrop ? Money(-vDrop) : string.Empty,
                When(vRow.RequestSentUtc),
                When(vRow.AnswerReceivedUtc),
                vRow.TimeTakenMs is { } vMs ? (vMs / 1000d).ToString("0.0", CultureInfo.InvariantCulture) : string.Empty,
                vRow.Outcome,
                Cell(vRow.Note),
                vRow.PeakMemoryGb is { } vPeak ? vPeak.ToString("0.0", CultureInfo.InvariantCulture) : string.Empty));
        }

        vText.AppendLine();
        vText.AppendLine($"Episode,{Cell(aRun.Title)} - Part {aRun.PartNumber}");
        vText.AppendLine($"Resolution,{aRun.Resolution}");
        vText.AppendLine($"{EpisodeOutput.RunIdLabel}{aRun.EpisodeRunId:D}");
        vText.AppendLine($"Calls,{aTotals.Calls}");
        vText.AppendLine($"Calls failed,{aTotals.Failed}");
        vText.AppendLine($"Total price shown USD,{Money(aTotals.PriceShownUsd)}");
        vText.AppendLine($"Total price paid USD,{Money(aTotals.PricePaidUsd)}");
        vText.AppendLine($"{aProvider} balance at the first call USD,{Money(aTotals.FirstBalanceUsd)}");
        vText.AppendLine($"{aProvider} balance after the last call USD,{Money(aTotals.LastBalanceUsd)}");
        vText.AppendLine($"Balance went down by USD,{Money(aTotals.BalanceDropUsd)}");
        vText.AppendLine($"First request,{When(aTotals.FirstRequestUtc)}");
        vText.AppendLine($"Finished file,{When(aTotals.FinishedFileUtc)}");
        vText.AppendLine($"First request to finished file,{Span(aTotals.SpanSeconds)}");
        vText.AppendLine($"Longest call,{Span(aTotals.LongestMs / 1000d)} {Cell(aTotals.LongestLabel)}");
        vText.AppendLine($"Shortest call,{Span(aTotals.ShortestMs / 1000d)}");
        vText.AppendLine($"Average call,{Span(aTotals.AverageMs / 1000d)}");
        return vText.ToString();
    }

    /// <summary>"1 h 02 min 05 s", "3 min 12 s" or "45 s".</summary>
    /// <param name="aSeconds">The seconds.</param>
    /// <returns>The words, or empty.</returns>
    public static string Span(double? aSeconds)
    {
        if (aSeconds is not { } vSeconds)
        {
            return string.Empty;
        }

        var vTime = TimeSpan.FromSeconds(Math.Round(vSeconds));
        return vTime.TotalHours >= 1
            ? $"{(int)vTime.TotalHours} h {vTime.Minutes:00} min {vTime.Seconds:00} s"
            : vTime.TotalMinutes >= 1 ? $"{vTime.Minutes} min {vTime.Seconds:00} s" : $"{vTime.Seconds} s";
    }

    private static string Money(decimal? aAmount)
        => aAmount is { } vAmount ? vAmount.ToString(vAmount != 0m && Math.Abs(vAmount) < 0.01m ? "0.0000" : "0.00", CultureInfo.InvariantCulture) : string.Empty;

    private static string When(DateTime? aUtc)
        => aUtc is { } vUtc ? DateTime.SpecifyKind(vUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty;

    private static string Cell(string? aText)
    {
        if (string.IsNullOrEmpty(aText))
        {
            return string.Empty;
        }

        var vText = aText.Replace("\r", " ").Replace("\n", " ");
        return vText.IndexOfAny(new[] { ',', '"' }) >= 0 ? "\"" + vText.Replace("\"", "\"\"") + "\"" : vText;
    }
}
