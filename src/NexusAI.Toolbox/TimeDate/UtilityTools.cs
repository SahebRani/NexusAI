using System.Text.Json;
using Microsoft.Extensions.AI;
using NexusAI.Core.Abstractions;

namespace NexusAI.Toolbox.TimeDate;

/// <summary>
/// Date/time awareness tool for agents.
/// </summary>
public sealed class DateTimeTools : IInvocableTool
{
    public string Name => "datetime";
    public string Description => "Date and time information and calculations";
    public string Category => "utility";

    [AIFunction("get_current_time", "Get the current date and time in various formats")]
    public static string GetCurrentTime(
        [System.ComponentModel.Description("Timezone offset in hours from UTC (e.g., 3.5 for UTC+3:30)")] double utcOffsetHours = 0)
    {
        var utc = DateTime.UtcNow;
        var local = utc.AddHours(utcOffsetHours);

        return JsonSerializer.Serialize(new
        {
            utc = utc.ToString("yyyy-MM-dd HH:mm:ss UTC"),
            local = local.ToString("yyyy-MM-dd HH:mm:ss"),
            unix_timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            iso8601 = DateTimeOffset.UtcNow.ToString("o"),
            day_of_week = utc.DayOfWeek.ToString(),
            week_of_year = System.Globalization.CultureInfo.CurrentCulture.Calendar
                .GetWeekOfYear(utc, System.Globalization.CalendarWeekRule.FirstDay, DayOfWeek.Monday),
            is_weekend = utc.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
        });
    }

    [AIFunction("date_difference", "Calculate the difference between two dates")]
    public static string DateDifference(
        [System.ComponentModel.Description("Start date (ISO 8601 format: yyyy-MM-dd)")] string startDate,
        [System.ComponentModel.Description("End date (ISO 8601 format: yyyy-MM-dd), defaults to today")] string? endDate = null)
    {
        try
        {
            var start = DateTime.Parse(startDate);
            var end = endDate is not null ? DateTime.Parse(endDate) : DateTime.UtcNow;
            var diff = end - start;

            return JsonSerializer.Serialize(new
            {
                start_date = start.ToString("yyyy-MM-dd"),
                end_date = end.ToString("yyyy-MM-dd"),
                total_days = (int)Math.Abs(diff.TotalDays),
                weeks = (int)Math.Abs(diff.TotalDays / 7),
                months = (int)Math.Abs((end.Year - start.Year) * 12 + end.Month - start.Month),
                years = Math.Abs(end.Year - start.Year),
                is_past = end < start,
                business_days = CalculateBusinessDays(start, end)
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("add_time", "Add or subtract time from a date")]
    public static string AddTime(
        [System.ComponentModel.Description("Base date (ISO 8601 format), defaults to now")] string? baseDate = null,
        [System.ComponentModel.Description("Days to add (negative to subtract)")] int days = 0,
        [System.ComponentModel.Description("Hours to add")] int hours = 0,
        [System.ComponentModel.Description("Minutes to add")] int minutes = 0)
    {
        try
        {
            var date = baseDate is not null ? DateTime.Parse(baseDate) : DateTime.UtcNow;
            var result = date.AddDays(days).AddHours(hours).AddMinutes(minutes);

            return JsonSerializer.Serialize(new
            {
                input = date.ToString("yyyy-MM-dd HH:mm:ss"),
                result = result.ToString("yyyy-MM-dd HH:mm:ss"),
                result_iso = result.ToString("o"),
                added = new { days, hours, minutes }
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    private static int CalculateBusinessDays(DateTime start, DateTime end)
    {
        if (start > end) (start, end) = (end, start);

        var count = 0;
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday)
                count++;
        }

        return count;
    }

    public Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        var result = invocation.ToolName switch
        {
            "get_current_time" => GetCurrentTime(),
            "date_difference" => DateDifference(
                invocation.Parameters.GetValueOrDefault("startDate")?.ToString() ?? DateTime.UtcNow.ToString("yyyy-MM-dd")),
            _ => JsonSerializer.Serialize(new { error = $"Unknown tool: {invocation.ToolName}" })
        };

        return Task.FromResult(ToolResult.Ok(result));
    }
}

/// <summary>
/// Calculator tool for mathematical computations.
/// </summary>
public sealed class CalculatorTools : IInvocableTool
{
    public string Name => "calculator";
    public string Description => "Mathematical calculations and statistical operations";
    public string Category => "utility";

    [AIFunction("calculate", "Evaluate a mathematical expression safely")]
    public static string Calculate(
        [System.ComponentModel.Description("Mathematical expression to evaluate (e.g., '2 + 3 * 4', 'sqrt(16)', 'pow(2,10)')")] string expression)
    {
        // Safe evaluation of basic math expressions
        try
        {
            var result = EvaluateExpression(expression.Trim());
            return JsonSerializer.Serialize(new
            {
                expression,
                result,
                formatted = FormatNumber(result)
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = $"Cannot evaluate '{expression}': {ex.Message}" });
        }
    }

    [AIFunction("statistics", "Calculate statistics for a list of numbers")]
    public static string Statistics(
        [System.ComponentModel.Description("Comma-separated list of numbers")] string numbers)
    {
        try
        {
            var values = numbers.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(n => double.Parse(n.Trim()))
                .ToList();

            if (values.Count == 0)
                return JsonSerializer.Serialize(new { error = "No valid numbers provided." });

            values.Sort();

            var mean = values.Average();
            var variance = values.Sum(v => Math.Pow(v - mean, 2)) / values.Count;
            var stdDev = Math.Sqrt(variance);

            var median = values.Count % 2 == 0
                ? (values[values.Count / 2 - 1] + values[values.Count / 2]) / 2.0
                : values[values.Count / 2];

            return JsonSerializer.Serialize(new
            {
                count = values.Count,
                sum = values.Sum(),
                mean = Math.Round(mean, 4),
                median = Math.Round(median, 4),
                mode = FindMode(values),
                min = values.Min(),
                max = values.Max(),
                range = values.Max() - values.Min(),
                variance = Math.Round(variance, 4),
                std_deviation = Math.Round(stdDev, 4),
                percentile_25 = Percentile(values, 25),
                percentile_75 = Percentile(values, 75)
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    private static double EvaluateExpression(string expr)
    {
        // Handle common math functions
        expr = System.Text.RegularExpressions.Regex.Replace(
            expr, @"sqrt\(([^)]+)\)",
            m => Math.Sqrt(double.Parse(m.Groups[1].Value)).ToString());

        expr = System.Text.RegularExpressions.Regex.Replace(
            expr, @"pow\(([^,]+),([^)]+)\)",
            m => Math.Pow(double.Parse(m.Groups[1].Value), double.Parse(m.Groups[2].Value)).ToString());

        expr = System.Text.RegularExpressions.Regex.Replace(
            expr, @"abs\(([^)]+)\)",
            m => Math.Abs(double.Parse(m.Groups[1].Value)).ToString());

        // Use DataTable for safe arithmetic evaluation
        var table = new System.Data.DataTable();
        var result = table.Compute(expr, null);
        return Convert.ToDouble(result);
    }

    private static string FormatNumber(double value)
    {
        if (Math.Abs(value) >= 1e9) return $"{value:E2}";
        if (value == Math.Floor(value)) return ((long)value).ToString("N0");
        return value.ToString("G6");
    }

    private static double? FindMode(List<double> values)
    {
        var groups = values.GroupBy(v => v).OrderByDescending(g => g.Count());
        var first = groups.First();
        return first.Count() > 1 ? first.Key : null;
    }

    private static double Percentile(List<double> sortedValues, double percentile)
    {
        var index = (percentile / 100.0) * (sortedValues.Count - 1);
        var lower = (int)Math.Floor(index);
        var upper = (int)Math.Ceiling(index);

        if (lower == upper) return sortedValues[lower];

        var fraction = index - lower;
        return sortedValues[lower] * (1 - fraction) + sortedValues[upper] * fraction;
    }

    public Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        var result = invocation.ToolName switch
        {
            "calculate" => Calculate(invocation.Parameters.GetValueOrDefault("expression")?.ToString() ?? "0"),
            "statistics" => Statistics(invocation.Parameters.GetValueOrDefault("numbers")?.ToString() ?? ""),
            _ => JsonSerializer.Serialize(new { error = $"Unknown tool: {invocation.ToolName}" })
        };

        return Task.FromResult(ToolResult.Ok(result));
    }
}
