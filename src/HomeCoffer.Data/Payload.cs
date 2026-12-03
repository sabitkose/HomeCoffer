using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace HomeCoffer.Data;

/// <summary>Builds the JSON object stored in a change-log row. Uses the writer directly (no reflection).</summary>
internal static class Payload
{
    public static string Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) }))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static void WriteSchedule(Utf8JsonWriter writer, ScheduleColumns schedule)
    {
        writer.WriteStartObject("schedule");
        writer.WriteString("frequency", schedule.Frequency);
        writer.WriteString("startMonth", schedule.StartMonth);
        writer.WriteString("startDate", schedule.StartDate);
        WriteNumberOrNull(writer, "dueDay", schedule.DueDay);
        writer.WriteString("dueDate", schedule.DueDate);
        writer.WriteString("endKind", schedule.EndKind);
        writer.WriteString("endDate", schedule.EndDate);
        WriteNumberOrNull(writer, "endCount", schedule.EndCount);
        writer.WriteEndObject();
    }

    internal static void WriteNumberOrNull(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
