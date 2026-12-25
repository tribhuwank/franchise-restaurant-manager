using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Franchise.Api.Hosting;

/// <summary>
/// Checks that hold for everything sent to the server, so no page has to repeat them: dates belong to this age, texts hold no
/// invisible control characters (the database and the accountant's export refuse them), and a number or text that doesn't fit is the sender's mistake, not a crash.
/// </summary>
public static partial class SaneInput
{
    const int FirstYear = 1900, LastYear = 2200;
    static bool Sane(int year) => year is >= FirstYear and <= LastYear;

    public static void AddSaneInput(this WebApplicationBuilder builder)
    {
        // A request with something missing or misspelt gets a 400 while developing too, as on the live server, not a 500.
        builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
            o.SerializerOptions.Converters.Add(new DayConverter());
            o.SerializerOptions.Converters.Add(new MomentConverter());
            o.SerializerOptions.Converters.Add(new TextConverter());
        });
        builder.Services.AddExceptionHandler<DoesNotFit>();
    }

    /// <summary>Dates in the address, such as ?from=2026-12-01.</summary>
    public static Task CheckQueryAsync(HttpContext http, RequestDelegate next)
    {
        foreach (var (name, values) in http.Request.Query)
            foreach (var v in values)
                if (v is not null && LooksLikeDate().Match(v) is { Success: true } m && !Sane(int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture)))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { [name] = ["Check the year of the date."] }).ExecuteAsync(http);
        return next(http);
    }

    [GeneratedRegex(@"^(\d{4})-\d\d-\d\d")]
    private static partial Regex LooksLikeDate();

    /// <summary>Everything except the characters nobody can type or see. New lines and tabs stay.</summary>
    public static string Clean(string s)
    {
        static bool Bad(char c) => c < ' ' && c is not ('\n' or '\r' or '\t') || c is '\uFFFE' or '\uFFFF';
        return s.Any(Bad) ? string.Concat(s.Where(c => !Bad(c))) : s;
    }

    sealed class TextConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.TokenType == JsonTokenType.String ? Clean(reader.GetString()!) : throw new JsonException("Expected a text.");
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Clean(reader.GetString()!);
        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WritePropertyName(options.DictionaryKeyPolicy?.ConvertName(value) ?? value);
    }

    sealed class DayConverter : JsonConverter<DateOnly>
    {
        public override DateOnly Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            DateOnly.TryParseExact(reader.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && Sane(d.Year) ? d : throw new JsonException("Expected a date.");
        public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        public override DateOnly ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Read(ref reader, type, options);
        public override void WriteAsPropertyName(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) => writer.WritePropertyName(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    sealed class MomentConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            reader.TryGetDateTimeOffset(out var d) && Sane(d.Year) ? d : throw new JsonException("Expected a date and time.");
        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }

    /// <summary>The last net: what the database refuses although the page let it through. Nothing was saved, and the person can put it right or try again.</summary>
    sealed class DoesNotFit(ILogger<DoesNotFit> log) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception e, CancellationToken ct)
        {
            var (status, words) = (e as PostgresException ?? (e as DbUpdateException)?.InnerException as PostgresException)?.SqlState switch
            {
                PostgresErrorCodes.NumericValueOutOfRange or PostgresErrorCodes.StringDataRightTruncation => (400, "A number is too big or a text is too long."),
                PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected => (409, "Somebody saved the same thing at the same moment. Refresh and try again."),
                PostgresErrorCodes.ForeignKeyViolation => (409, "This uses something that isn't there any more, or something else still uses it. Refresh and try again."),
                _ => e is DbUpdateConcurrencyException ? (409, "Somebody else changed this at the same moment. Refresh and try again.") : (0, ""),
            };
            if (status == 0) return false;
            log.LogWarning(e, "{Method} {Path} was refused by the database", http.Request.Method, http.Request.Path);
            http.Response.StatusCode = status;
            await Results.Problem(words, statusCode: status).ExecuteAsync(http);
            return true;
        }
    }
}
