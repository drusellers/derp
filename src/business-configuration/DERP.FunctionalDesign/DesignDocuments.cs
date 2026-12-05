using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DERP.FunctionalDesign;

public sealed record DefinitionHeader(int FormatVersion, string Id, int Version, int BindingVersion, string Title);
public sealed record DesignOption(string Id, string Label);
public sealed record AnswerCondition(string QuestionId, [property: JsonPropertyName("equals")] JsonElement Value);
public sealed record DesignQuestion(string Id, string Kind, [property: JsonRequired] bool Required, string Binding,
    IReadOnlyList<DesignOption>? Options = null, string? Reference = null, IReadOnlyList<AnswerCondition>? When = null)
{
    public string Markdown { get; init; } = "";
}
public sealed record DesignDefinition(DefinitionHeader Header, string Hash, string Markdown, IReadOnlyList<DesignQuestion> Questions);
public sealed record DesignAnswer(string QuestionId, JsonElement Value, bool Reviewed = false, string? Notes = null);
public sealed record ResponseHeader(int FormatVersion, string DefinitionId, int DefinitionVersion, string DefinitionHash, Guid SessionId, Guid SessionVersion, string Name, string EnvironmentName);
public sealed record AnswerDocument(ResponseHeader Header, IReadOnlyList<DesignAnswer> Answers);

/// <summary>Strict, bounded Markdown/JSON exchange. Question text and essays are never executable instructions.</summary>
public static class DesignDocuments
{
    public static JsonSerializerOptions Json { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false, MaxDepth = 32
    };
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private static MatchCollection Blocks(string source, string kind) => Regex.Matches(source,
        @"^```" + Regex.Escape(kind) + @"\r?\n([\s\S]*?)^```[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.NonBacktracking);
    private static T Parse<T>(string json)
    {
        try
        {
            Canonical(JsonSerializer.Deserialize<JsonElement>(json, Json)); // Reject ambiguous duplicate keys before typed binding.
            return JsonSerializer.Deserialize<T>(json, Json) ?? throw new ArgumentException("A metadata object is required.");
        }
        catch (JsonException ex) { throw new ArgumentException("Invalid FDD JSON metadata or unknown fields.", ex); }
    }
    public static JsonElement Canonical(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) Write(value, writer);
        try { return JsonSerializer.Deserialize<JsonElement>(stream.ToArray(), Json); }
        catch (JsonException ex) { throw new ArgumentException("Invalid or excessively nested answer JSON.", ex); }
        static void Write(JsonElement element, Utf8JsonWriter writer)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var properties = element.EnumerateObject().ToArray();
                if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length) throw new ArgumentException("Duplicate JSON properties are not allowed.");
                writer.WriteStartObject();
                foreach (var p in properties.OrderBy(p => p.Name, StringComparer.Ordinal)) { writer.WritePropertyName(p.Name); Write(p.Value, writer); }
                writer.WriteEndObject();
            }
            else if (element.ValueKind == JsonValueKind.Array)
            { writer.WriteStartArray(); foreach (var item in element.EnumerateArray()) Write(item, writer); writer.WriteEndArray(); }
            else if (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var number))
                writer.WriteRawValue(number.ToString("G29", System.Globalization.CultureInfo.InvariantCulture));
            else element.WriteTo(writer);
        }
    }
    private static void Bound(string source)
    { if (source is null || source.Length > 1_000_000) throw new ArgumentException("FDD Markdown is required and must fit one million characters."); }

    public static DesignDefinition ReadDefinition(string source)
    {
        Bound(source);
        var headers = Blocks(source, "fdd-definition");
        if (headers.Count != 1) throw new ArgumentException("Exactly one fdd-definition block is required.");
        var header = Parse<DefinitionHeader>(headers[0].Groups[1].Value);
        if (header.FormatVersion != 1 || header.BindingVersion != 1 || header.Version < 1 || !Id(header.Id) || string.IsNullOrWhiteSpace(header.Title))
            throw new ArgumentException("Unknown or invalid FDD definition format/binding version.");
        var questions = new List<DesignQuestion>();
        foreach (Match section in Regex.Matches(source, @"^## ([a-z0-9-]+)\r?\n([\s\S]*?)(?=^## |\z)", RegexOptions.Multiline))
        {
            var body = section.Groups[2].Value;
            var blocks = Blocks(body, "fdd-question");
            if (blocks.Count != 1) throw new ArgumentException("Every question needs one fdd-question metadata block.");
            var q = Parse<DesignQuestion>(blocks[0].Groups[1].Value);
            if (q.Id != section.Groups[1].Value || !Id(q.Id) || questions.Any(p => p.Id == q.Id)
                || q.Kind is not ("single" or "multiple" or "boolean" or "reference" or "essay" or "json" or "text")
                || !DesignBindings.Known(q.Binding) || !DesignBindings.KindMatches(q.Binding, q.Kind)
                || q.When?.Any(c => c is null || !questions.Any(p => p.Id == c.QuestionId) || c.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) == true)
                throw new ArgumentException("Invalid/duplicate question, binding or forward/cyclic condition.");
            if (q.Kind is "single" or "multiple" && (q.Options is null || q.Options.Count == 0 || q.Options.Any(o => o is null || !Id(o.Id) || string.IsNullOrWhiteSpace(o.Label))
                || q.Options.Select(o => o.Id).Distinct().Count() != q.Options.Count)) throw new ArgumentException("Choice questions require distinct stable option IDs and labels.");
            if (q.Kind == "reference" && q.Reference != (q.Binding switch
                { "customer-ship-to" => "customer", "freight-origin" or "warehouse-facility" => "warehouse", "warehouse-default-bin" or "warehouse-staging-bin" => "warehouse-bin", _ => "gl-account" }))
                throw new ArgumentException("Unknown reference kind.");
            questions.Add(q with { Markdown = body.Remove(blocks[0].Index, blocks[0].Length).Trim() });
        }
        if (questions.Count is < 1 or > 100 || Blocks(source, "fdd-question").Count != questions.Count)
            throw new ArgumentException("Supply 1–100 valid question sections.");
        return new(header, Hash(source), source, questions.AsReadOnly());
    }

    public static DesignAnswer Normalize(DesignDefinition definition, DesignAnswer answer)
    {
        var question = definition.Questions.SingleOrDefault(q => q.Id == answer.QuestionId) ?? throw new ArgumentException("Unknown question.");
        if (answer.Reviewed && (question.Kind != "essay" || string.IsNullOrWhiteSpace(answer.Notes))) throw new ArgumentException("Reviewed essays require an explicit rationale; review flags do not apply to typed selections.");
        if (answer.Value.ValueKind != JsonValueKind.Undefined && answer.Value.GetRawText().Length > 100000) throw new ArgumentException("An individual structured answer must fit 100000 characters.");
        if (answer.Notes?.Length > 10000) throw new ArgumentException("Decision notes must fit 10000 characters.");
        if (answer.Value.ValueKind == JsonValueKind.Null) return answer with { Reviewed = false, Notes = null };
        var valid = question.Kind switch
        {
            "boolean" => answer.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "single" => answer.Value.ValueKind == JsonValueKind.String && question.Options!.Any(o => o.Id == answer.Value.GetString()),
            "multiple" => answer.Value.ValueKind == JsonValueKind.Array && answer.Value.GetArrayLength() is > 0 and <= 50
                && answer.Value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String && question.Options!.Any(o => o.Id == v.GetString()))
                && answer.Value.EnumerateArray().Select(v => v.GetString()).Distinct().Count() == answer.Value.GetArrayLength(),
            "reference" => answer.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(answer.Value.GetString()) && answer.Value.GetString()!.Length <= (question.Reference == "warehouse-bin" ? 101 : 50),
            "text" => answer.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(answer.Value.GetString()) && answer.Value.GetString()!.Length <= 4096 && !answer.Value.GetString()!.Any(char.IsControl),
            "essay" => answer.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(answer.Value.GetString()) && answer.Value.GetString()!.Length <= 10000,
            "json" => answer.Value.ValueKind == JsonValueKind.Array && answer.Value.GetArrayLength() <= 100,
            _ => false
        };
        if (!valid) throw new ArgumentException($"Invalid answer for {question.Id} ({question.Kind}). Use JSON null to clear an answer.");
        var value = question.Kind switch
        {
            "multiple" => JsonSerializer.SerializeToElement(answer.Value.EnumerateArray().Select(v => v.GetString()!).Order(StringComparer.Ordinal).ToArray(), Json),
            "reference" => JsonSerializer.SerializeToElement(question.Reference == "warehouse-bin" ? NormalizeBinReference(answer.Value.GetString()!) : question.Reference == "warehouse" ? DERP.Warehouse.WarehouseFacility.NormalizeCode(answer.Value.GetString()!) : question.Reference == "customer" ? answer.Value.GetString()!.Trim().ToUpperInvariant() : answer.Value.GetString()!.Trim(), Json),
            _ => Canonical(answer.Value)
        };
        return answer with { Value = value, Notes = string.IsNullOrWhiteSpace(answer.Notes) ? null : answer.Notes.Trim() };
    }

    public static string NormalizeBinReference(string value)
    {
        var parts = value.Split('/');
        if (parts.Length != 2) throw new ArgumentException("Use an exact WAREHOUSE/BIN reference.");
        return DERP.Warehouse.WarehouseFacility.NormalizeCode(parts[0]) + "/" + DERP.Warehouse.WarehouseFacility.NormalizeCode(parts[1]);
    }

    public static IReadOnlySet<string> Active(DesignDefinition definition, IReadOnlyList<DesignAnswer> answers)
    {
        var byId = answers.ToDictionary(a => a.QuestionId);
        var active = new HashSet<string>();
        foreach (var question in definition.Questions)
            if (question.When is null || question.When.All(c => active.Contains(c.QuestionId) && byId.TryGetValue(c.QuestionId, out var a)
                && JsonElement.DeepEquals(a.Value, c.Value))) active.Add(question.Id);
        return active;
    }
    public static AnswerDocument ReadAnswers(string markdown)
    {
        Bound(markdown);
        var headers = Blocks(markdown, "fdd-response");
        if (headers.Count != 1) throw new ArgumentException("Exactly one fdd-response header is required.");
        var header = Parse<ResponseHeader>(headers[0].Groups[1].Value);
        var blocks = Blocks(markdown, "fdd-answer");
        if (blocks.Count is < 1 or > 100) throw new ArgumentException("Supply 1–100 answer blocks.");
        var answers = blocks.Cast<Match>().Select(m => Parse<DesignAnswer>(m.Groups[1].Value)).ToArray();
        if (header.FormatVersion != 1 || answers.Length is < 1 or > 100 || answers.Any(a => a is null || !Id(a.QuestionId))
            || answers.Select(a => a.QuestionId).Distinct().Count() != answers.Length) throw new ArgumentException("Invalid or duplicate answer blocks.");
        return new(header, answers);
    }
    public static string Export(DesignSession session)
    {
        var definition = ReadDefinition(session.DefinitionMarkdown);
        var answers = session.Answers().ToDictionary(a => a.QuestionId);
        var active = Active(definition, session.Answers());
        var text = new StringBuilder($"# {definition.Header.Title}\n\nInterview: {session.Name}\n\nDatabase configuration scope: {(session.EnvironmentName == "" ? "global" : session.EnvironmentName)}\n\nDraft answers do not configure DERP. Review a fresh plan before applying. Never enter secrets.\n\n");
        text.AppendLine("```fdd-response");
        text.AppendLine(JsonSerializer.Serialize(new ResponseHeader(1, definition.Header.Id, definition.Header.Version, definition.Hash, session.Id, session.Version, session.Name, session.EnvironmentName), Json));
        text.AppendLine("```\n");
        foreach (var q in definition.Questions)
        {
            text.AppendLine($"## {q.Id}\n\n{q.Markdown}\n\nActive: {active.Contains(q.Id)}\n");
            if (q.Options is not null) foreach (var option in q.Options) text.AppendLine($"- `{option.Id}`: {option.Label}");
            text.AppendLine("\n```fdd-answer");
            text.AppendLine(JsonSerializer.Serialize(answers.GetValueOrDefault(q.Id) ?? new(q.Id, JsonSerializer.SerializeToElement<object?>(null)), Json));
            text.AppendLine("```\n");
        }
        var markdown = text.ToString(); Bound(markdown); return markdown;
    }
    private static bool Id(string? value) => value is not null && Regex.IsMatch(value, "^[a-z][a-z0-9-]{0,79}$");
}

public static class DesignCatalog
{
    private static readonly Lazy<IReadOnlyList<DesignDefinition>> definitions = new(() =>
    {
        var assembly = typeof(DesignCatalog).Assembly;
        var catalog = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".md", StringComparison.Ordinal)).Order().Select(name =>
        { using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!); return DesignDocuments.ReadDefinition(reader.ReadToEnd()); }).ToArray();
        if (catalog.Select(d => (d.Header.Id, d.Header.Version)).Distinct().Count() != catalog.Length) throw new InvalidOperationException("Duplicate published FDD definition identities/versions.");
        return Array.AsReadOnly(catalog);
    });
    public static IReadOnlyList<DesignDefinition> All => definitions.Value;
    public static DesignDefinition Get(string id, int version) => All.SingleOrDefault(d => d.Header.Id == id && d.Header.Version == version)
        ?? throw new KeyNotFoundException("FDD definition/version was not found.");
}
