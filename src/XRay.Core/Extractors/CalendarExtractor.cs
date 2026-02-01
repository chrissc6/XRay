using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts events and metadata from calendar files (.ics, .ical, .vcs)
/// </summary>
public class CalendarExtractor : IExtractor
{
    public string Name => "CalendarExtractor";
    public int Priority => 26; // Specialized format

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ics", ".ical", ".icalendar", ".vcs", ".ifb"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/calendar",
        "application/ics"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var content = File.ReadAllText(filePath);
                var ext = Path.GetExtension(filePath).ToLowerInvariant();

                pack.Metadata["format"] = GetFormatName(ext);

                // Unfold lines (iCalendar uses line folding)
                content = UnfoldLines(content);

                // Extract calendar properties
                ExtractCalendarProperties(content, pack);

                // Extract events
                var events = ExtractEvents(content);
                pack.Metadata["eventCount"] = events.Count;

                if (events.Count > 0)
                {
                    // Summarize events
                    var eventSummaries = events.Take(50).Select(e => new
                    {
                        e.Summary,
                        e.StartDate,
                        e.EndDate,
                        e.Location,
                        e.IsAllDay,
                        e.IsRecurring
                    }).ToList();

                    pack.Metadata["events"] = eventSummaries;

                    // Date range
                    var startDates = events.Where(e => e.StartDateTime.HasValue).Select(e => e.StartDateTime!.Value).ToList();
                    if (startDates.Count > 0)
                    {
                        pack.Metadata["earliestEvent"] = startDates.Min().ToString("yyyy-MM-dd");
                        pack.Metadata["latestEvent"] = startDates.Max().ToString("yyyy-MM-dd");
                    }

                    // Count recurring events
                    var recurringCount = events.Count(e => e.IsRecurring);
                    if (recurringCount > 0)
                        pack.Metadata["recurringEventCount"] = recurringCount;

                    // Event text content
                    var descriptions = events
                        .Where(e => !string.IsNullOrEmpty(e.Description))
                        .Select(e => $"[{e.Summary}]\n{e.Description}")
                        .Take(20)
                        .ToList();

                    if (descriptions.Count > 0)
                    {
                        pack.Content.TextChunks.Add(new TextChunk
                        {
                            Text = string.Join("\n\n---\n\n", descriptions),
                            Location = new ChunkLocation { Section = "event_descriptions" }
                        });
                    }
                }

                // Extract todos/tasks
                var todos = ExtractTodos(content);
                if (todos.Count > 0)
                {
                    pack.Metadata["todoCount"] = todos.Count;
                    pack.Metadata["todos"] = todos.Take(30).Select(t => new
                    {
                        t.Summary,
                        t.Due,
                        t.Priority,
                        t.Status
                    }).ToList();
                }

                // Extract timezone info
                var timezones = ExtractTimezones(content);
                if (timezones.Count > 0)
                    pack.Metadata["timezones"] = timezones;

                // Extract alarms count
                var alarmCount = Regex.Matches(content, @"BEGIN:VALARM", RegexOptions.IgnoreCase).Count;
                if (alarmCount > 0)
                    pack.Metadata["alarmCount"] = alarmCount;

                // Extract attendees
                var attendees = ExtractAttendees(content);
                if (attendees.Count > 0)
                {
                    pack.Metadata["uniqueAttendees"] = attendees.Count;
                    if (attendees.Count <= 30)
                        pack.Metadata["attendees"] = attendees;
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"CalendarExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static string UnfoldLines(string content)
    {
        // iCalendar spec: lines starting with space/tab are continuations
        return Regex.Replace(content, @"\r?\n[ \t]", "");
    }

    private static void ExtractCalendarProperties(string content, EvidencePack pack)
    {
        // Version
        var versionMatch = Regex.Match(content, @"VERSION:(\d+\.\d+)", RegexOptions.IgnoreCase);
        if (versionMatch.Success)
            pack.Metadata["icalVersion"] = versionMatch.Groups[1].Value;

        // Product ID
        var prodIdMatch = Regex.Match(content, @"PRODID:(.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
        if (prodIdMatch.Success)
            pack.Metadata["producer"] = prodIdMatch.Groups[1].Value.Trim();

        // Calendar name
        var calNameMatch = Regex.Match(content, @"X-WR-CALNAME:(.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
        if (calNameMatch.Success)
            pack.Metadata["calendarName"] = calNameMatch.Groups[1].Value.Trim();

        // Method (REQUEST, PUBLISH, etc.)
        var methodMatch = Regex.Match(content, @"METHOD:(\w+)", RegexOptions.IgnoreCase);
        if (methodMatch.Success)
            pack.Metadata["method"] = methodMatch.Groups[1].Value;
    }

    private static List<CalendarEvent> ExtractEvents(string content)
    {
        var events = new List<CalendarEvent>();
        var eventMatches = Regex.Matches(content, @"BEGIN:VEVENT([\s\S]*?)END:VEVENT", RegexOptions.IgnoreCase);

        foreach (Match match in eventMatches)
        {
            var eventContent = match.Groups[1].Value;
            var evt = new CalendarEvent();

            // Summary/Title
            var summaryMatch = Regex.Match(eventContent, @"SUMMARY[;:](.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (summaryMatch.Success)
                evt.Summary = DecodeValue(summaryMatch.Groups[1].Value.Trim());

            // Description
            var descMatch = Regex.Match(eventContent, @"DESCRIPTION[;:](.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (descMatch.Success)
                evt.Description = DecodeValue(descMatch.Groups[1].Value.Trim());

            // Location
            var locMatch = Regex.Match(eventContent, @"LOCATION[;:](.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (locMatch.Success)
                evt.Location = DecodeValue(locMatch.Groups[1].Value.Trim());

            // Start date/time
            var startMatch = Regex.Match(eventContent, @"DTSTART[;:]([^:\r\n]*:)?(\d+T?\d*Z?)", RegexOptions.IgnoreCase);
            if (startMatch.Success)
            {
                var dateStr = startMatch.Groups[2].Value;
                evt.StartDate = FormatDateForDisplay(dateStr);
                evt.StartDateTime = ParseICalDate(dateStr);
                evt.IsAllDay = dateStr.Length == 8; // YYYYMMDD format = all day
            }

            // End date/time
            var endMatch = Regex.Match(eventContent, @"DTEND[;:]([^:\r\n]*:)?(\d+T?\d*Z?)", RegexOptions.IgnoreCase);
            if (endMatch.Success)
            {
                evt.EndDate = FormatDateForDisplay(endMatch.Groups[2].Value);
            }

            // Recurrence rule
            var rruleMatch = Regex.Match(eventContent, @"RRULE:(.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (rruleMatch.Success)
            {
                evt.IsRecurring = true;
                evt.RecurrenceRule = rruleMatch.Groups[1].Value.Trim();
            }

            // UID
            var uidMatch = Regex.Match(eventContent, @"UID:(.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (uidMatch.Success)
                evt.Uid = uidMatch.Groups[1].Value.Trim();

            // Organizer
            var orgMatch = Regex.Match(eventContent, @"ORGANIZER[;:].*?(?:CN=([^;:]+)|mailto:([^\s;]+))", RegexOptions.IgnoreCase);
            if (orgMatch.Success)
                evt.Organizer = (orgMatch.Groups[1].Value + orgMatch.Groups[2].Value).Trim();

            // Status
            var statusMatch = Regex.Match(eventContent, @"STATUS:(\w+)", RegexOptions.IgnoreCase);
            if (statusMatch.Success)
                evt.Status = statusMatch.Groups[1].Value;

            events.Add(evt);
        }

        return events;
    }

    private static List<TodoItem> ExtractTodos(string content)
    {
        var todos = new List<TodoItem>();
        var todoMatches = Regex.Matches(content, @"BEGIN:VTODO([\s\S]*?)END:VTODO", RegexOptions.IgnoreCase);

        foreach (Match match in todoMatches)
        {
            var todoContent = match.Groups[1].Value;
            var todo = new TodoItem();

            var summaryMatch = Regex.Match(todoContent, @"SUMMARY[;:](.+?)(?:\r?\n|$)", RegexOptions.IgnoreCase);
            if (summaryMatch.Success)
                todo.Summary = DecodeValue(summaryMatch.Groups[1].Value.Trim());

            var dueMatch = Regex.Match(todoContent, @"DUE[;:]([^:\r\n]*:)?(\d+T?\d*Z?)", RegexOptions.IgnoreCase);
            if (dueMatch.Success)
                todo.Due = FormatDateForDisplay(dueMatch.Groups[2].Value);

            var priorityMatch = Regex.Match(todoContent, @"PRIORITY:(\d+)", RegexOptions.IgnoreCase);
            if (priorityMatch.Success && int.TryParse(priorityMatch.Groups[1].Value, out var priority))
                todo.Priority = priority;

            var statusMatch = Regex.Match(todoContent, @"STATUS:(\w+)", RegexOptions.IgnoreCase);
            if (statusMatch.Success)
                todo.Status = statusMatch.Groups[1].Value;

            var percentMatch = Regex.Match(todoContent, @"PERCENT-COMPLETE:(\d+)", RegexOptions.IgnoreCase);
            if (percentMatch.Success && int.TryParse(percentMatch.Groups[1].Value, out var percent))
                todo.PercentComplete = percent;

            todos.Add(todo);
        }

        return todos;
    }

    private static List<string> ExtractTimezones(string content)
    {
        var timezones = new List<string>();
        var tzMatches = Regex.Matches(content, @"TZID[;=:]([^\r\n;]+)", RegexOptions.IgnoreCase);

        foreach (Match match in tzMatches)
        {
            var tz = match.Groups[1].Value.Trim();
            if (!timezones.Contains(tz))
                timezones.Add(tz);
        }

        return timezones;
    }

    private static List<string> ExtractAttendees(string content)
    {
        var attendees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var attendeeMatches = Regex.Matches(content, @"ATTENDEE[;:].*?(?:CN=([^;:\r\n]+)|mailto:([^\s;\r\n]+))", RegexOptions.IgnoreCase);

        foreach (Match match in attendeeMatches)
        {
            var name = match.Groups[1].Value.Trim();
            var email = match.Groups[2].Value.Trim();

            var attendee = !string.IsNullOrEmpty(name) ? name : email;
            if (!string.IsNullOrEmpty(attendee))
                attendees.Add(attendee);
        }

        return attendees.ToList();
    }

    private static string DecodeValue(string value)
    {
        // Remove parameter prefixes
        if (value.Contains(':'))
        {
            var colonIdx = value.LastIndexOf(':');
            value = value[(colonIdx + 1)..];
        }

        // Decode escaped characters
        value = value.Replace("\\n", "\n")
                    .Replace("\\,", ",")
                    .Replace("\\;", ";")
                    .Replace("\\\\", "\\");

        return value;
    }

    private static string FormatDateForDisplay(string icalDate)
    {
        var dt = ParseICalDate(icalDate);
        if (dt.HasValue)
        {
            return icalDate.Length == 8 
                ? dt.Value.ToString("yyyy-MM-dd") 
                : dt.Value.ToString("yyyy-MM-dd HH:mm");
        }
        return icalDate;
    }

    private static DateTime? ParseICalDate(string icalDate)
    {
        try
        {
            // Format: YYYYMMDD or YYYYMMDDTHHMMSS or YYYYMMDDTHHMMSSZ
            if (icalDate.Length >= 8)
            {
                var year = int.Parse(icalDate[..4]);
                var month = int.Parse(icalDate[4..6]);
                var day = int.Parse(icalDate[6..8]);

                var hour = 0;
                var minute = 0;
                var second = 0;

                if (icalDate.Length >= 15 && icalDate[8] == 'T')
                {
                    hour = int.Parse(icalDate[9..11]);
                    minute = int.Parse(icalDate[11..13]);
                    second = int.Parse(icalDate[13..15]);
                }

                return new DateTime(year, month, day, hour, minute, second, 
                    icalDate.EndsWith("Z") ? DateTimeKind.Utc : DateTimeKind.Unspecified);
            }
        }
        catch
        {
            // Invalid date format
        }
        return null;
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".ics" or ".ical" or ".icalendar" => "iCalendar (ICS)",
        ".vcs" => "vCalendar (VCS)",
        ".ifb" => "iCalendar Free/Busy",
        _ => $"Calendar ({ext})"
    };

    private class CalendarEvent
    {
        public string Summary { get; set; } = "";
        public string Description { get; set; } = "";
        public string Location { get; set; } = "";
        public string StartDate { get; set; } = "";
        public string EndDate { get; set; } = "";
        public DateTime? StartDateTime { get; set; }
        public bool IsAllDay { get; set; }
        public bool IsRecurring { get; set; }
        public string RecurrenceRule { get; set; } = "";
        public string Uid { get; set; } = "";
        public string Organizer { get; set; } = "";
        public string Status { get; set; } = "";
    }

    private class TodoItem
    {
        public string Summary { get; set; } = "";
        public string Due { get; set; } = "";
        public int Priority { get; set; }
        public string Status { get; set; } = "";
        public int PercentComplete { get; set; }
    }
}
