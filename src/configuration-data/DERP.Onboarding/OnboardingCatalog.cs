using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions.Onboarding;

namespace DERP.Onboarding;

public sealed class OnboardingCatalog(IEnumerable<IOnboardingContributor> contributors)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public IReadOnlyList<OnboardingModuleSection> Snapshot()
    {
        var modules = contributors.ToArray();
        if (modules.Select(m => m.ModuleId).Distinct(StringComparer.Ordinal).Count() != modules.Length)
            throw new ArgumentException("Duplicate onboarding module.");
        var sections = modules.SelectMany(m =>
        {
            Identifier(m.ModuleId);
            return m.GetSections().Select(s => new OnboardingModuleSection(m.ModuleId, s with
            {
                Items = s.Items.OrderBy(i => i.Order).ThenBy(i => i.Id, StringComparer.Ordinal)
                    .Select(i => i with { Dependencies = i.Dependencies.Order(StringComparer.Ordinal).ToArray() }).ToArray()
            }));
        }).OrderBy(s => s.Section.Order).ThenBy(s => s.ModuleId, StringComparer.Ordinal).ThenBy(s => s.Section.Id, StringComparer.Ordinal).ToArray();
        if (sections.Length > 100 || sections.Select(s => s.Section.Id).Distinct().Count() != sections.Length)
            throw new ArgumentException("Supply at most 100 uniquely identified sections.");
        var items = new Dictionary<string, OnboardingItemDefinition>(StringComparer.Ordinal);
        foreach (var section in sections)
        {
            Identifier(section.Section.Id); Text(section.Section.Title, 200);
            if (section.Section.Version < 1) throw new ArgumentException("Section version must be positive.");
            foreach (var item in section.Section.Items)
            {
                Validate(item);
                if (!items.TryAdd(item.Id, item)) throw new ArgumentException("Duplicate onboarding item.");
            }
        }
        if (items.Count > 1000) throw new ArgumentException("Too many onboarding items.");
        var visited = new HashSet<string>(); var path = new HashSet<string>();
        void Visit(string id)
        {
            if (!items.ContainsKey(id)) throw new ArgumentException("Unknown onboarding dependency.");
            if (visited.Contains(id)) return;
            if (!path.Add(id)) throw new ArgumentException("Cyclic onboarding dependency.");
            foreach (var dependency in items[id].Dependencies) Visit(dependency);
            path.Remove(id); visited.Add(id);
        }
        foreach (var id in items.Keys) Visit(id);
        // Round trip so module-owned mutable collections cannot alter the retained catalog.
        return JsonSerializer.Deserialize<OnboardingModuleSection[]>(Serialize(sections), Json)!;
    }

    public static void Validate(OnboardingItemDefinition item)
    {
        Identifier(item.Id); Text(item.Title, 200);
        if (item.Version < 1 || !Enum.IsDefined(item.Kind) || item.AnswerKind is { } kind && !Enum.IsDefined(kind))
            throw new ArgumentException("Invalid item kind/version.");
        if (item.Description?.Length > 8000 || item.Options.Count > 100 || item.Dependencies.Count > 100
            || item.Dependencies.Distinct().Count() != item.Dependencies.Count)
            throw new ArgumentException("Item metadata exceeds limits or repeats dependencies.");
        if (item.Kind == OnboardingItemKind.Question && item.AnswerKind is null)
            throw new ArgumentException("Questions require typed answer metadata.");
        bool choice = item.AnswerKind is OnboardingAnswerKind.SingleChoice or OnboardingAnswerKind.MultipleChoice;
        if (choice && item.Options.Count == 0 || !choice && item.Options.Count != 0
            || item.Options.Distinct().Count() != item.Options.Count)
            throw new ArgumentException("Invalid answer options.");
        if (item.AllowedReferences.Count > 20 || item.AllowedReferences.Distinct().Count() != item.AllowedReferences.Count)
            throw new ArgumentException("Invalid reference type restrictions.");
        foreach (var reference in item.AllowedReferences) { Identifier(reference.ModuleId); Identifier(reference.Kind); }
        foreach (var option in item.Options) Text(option, 200);
        foreach (var id in item.Dependencies) Identifier(id);
    }
    public static void Answer(OnboardingItemDefinition definition, JsonElement content)
    {
        var valid = definition.AnswerKind switch
        {
            OnboardingAnswerKind.Text => content.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(content.GetString()),
            OnboardingAnswerKind.Boolean => content.ValueKind is JsonValueKind.True or JsonValueKind.False,
            OnboardingAnswerKind.Number => content.ValueKind == JsonValueKind.Number && content.TryGetDecimal(out _),
            OnboardingAnswerKind.SingleChoice => content.ValueKind == JsonValueKind.String && definition.Options.Contains(content.GetString()!),
            OnboardingAnswerKind.MultipleChoice => content.ValueKind == JsonValueKind.Array && content.GetArrayLength() is > 0 and <= 100
                && content.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String && definition.Options.Contains(v.GetString()!))
                && content.EnumerateArray().Select(v => v.GetString()).Distinct().Count() == content.GetArrayLength(),
            _ => false
        };
        if (!valid) throw new ArgumentException("Invalid typed answer.");
        Payload(content);
    }
    public static void Payload(JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null || value.GetRawText().Length > 16000)
            throw new ArgumentException("Entry content is required and limited to 16000 characters.");
        try { using var document = JsonDocument.Parse(value.GetRawText(), new() { MaxDepth = 16 }); }
        catch (JsonException) { throw new ArgumentException("Entry content exceeds the supported JSON depth."); }
    }
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static void Identifier(string value)
    {
        if (value is null || !Regex.IsMatch(value, "^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$")) throw new ArgumentException("Invalid stable identifier.");
    }
    public static void Text(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
            throw new ArgumentException($"Text is required and limited to {max} characters.");
    }
}
