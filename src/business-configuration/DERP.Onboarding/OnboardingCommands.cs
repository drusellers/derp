using System.Text.Json;
using DERP.Abstractions.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace DERP.Onboarding;

public sealed partial class OnboardingService
{
    public Task<OnboardingResult> Start(Guid companyId, StartOnboarding request, CancellationToken ct = default) =>
        Execute(companyId, request.OnboardingId, request.CommandId, Guid.Empty, "Start", request, null, null, async (db, root, _) =>
        {
            var items = new Dictionary<string, OnboardingItem>();
            foreach (var section in Sections(root))
                foreach (var definition in section.Section.Items)
                {
                    var item = CreateItem(root, section.ModuleId, section.Section.Id, definition);
                    db.Items.Add(item); items.Add(definition.Id, item);
                }
            foreach (var item in items.Values)
                foreach (var dependency in Definition(item).Dependencies)
                    db.Dependencies.Add(new() { CompanyId = companyId, OnboardingId = root.Id, ItemId = item.Id, DependsOnItemId = items[dependency].Id });
            Append(db, root, "onboarding", null, OnboardingEntryType.StatusChange, new { Action = "Started" }, OnboardingStage.Discovery);
            await Task.CompletedTask; return null;
        }, ct);

    private static OnboardingItem CreateItem(CompanyOnboarding root, string module, string section, OnboardingItemDefinition definition)
    {
        var snapshot = OnboardingCatalog.Serialize(definition);
        return new() { Id = Guid.NewGuid(), CompanyId = root.CompanyId, OnboardingId = root.Id,
            ModuleId = module, SectionId = section, DefinitionId = definition.Id, DefinitionVersion = definition.Version,
            Title = definition.Title, Description = definition.Description, Kind = definition.Kind, Required = definition.Required,
            Order = definition.Order, DefinitionSnapshot = snapshot, DefinitionHash = OnboardingCatalog.Hash(snapshot) };
    }

    public Task<OnboardingResult> Record(Guid companyId, Guid id, RecordOnboardingEntry request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Record", request, request.ItemId, request.ModuleId, async (db, root, item) =>
        {
            Module(root, request.ModuleId);
            if (!Enum.IsDefined(request.EntryType) || !Enum.IsDefined(request.Stage) || request.EntryType == OnboardingEntryType.StatusChange)
                throw new ArgumentException("Use typed commands for status history.");
            OnboardingCatalog.Payload(request.Content);
            if (request.SourceModuleId is not null) { OnboardingCatalog.Identifier(request.SourceModuleId); Module(root, request.SourceModuleId); }
            if (item is not null)
            {
                Editable(item);
                if (item.ModuleId != request.ModuleId) throw new ArgumentException("Entry module must match the item.");
            }
            if (request.EntryType == OnboardingEntryType.Answer)
            {
                if (item?.Kind != OnboardingItemKind.Question) throw new ArgumentException("Answers require a predefined question.");
                OnboardingCatalog.Answer(Definition(item), request.Content);
            }
            if (request.EntryType is OnboardingEntryType.Note or OnboardingEntryType.Decision)
            {
                if (request.Content.ValueKind != JsonValueKind.String) throw new ArgumentException("Notes and decisions require text.");
                OnboardingCatalog.Text(request.Content.GetString(), 16000);
            }
            if (request.SupersedesEntryId is { } priorId)
            {
                var prior = await Entry(db, root, priorId, ct);
                if (prior.ItemId != request.ItemId || prior.ModuleId != request.ModuleId || prior.EntryType != request.EntryType
                    || prior.EntryType is not (OnboardingEntryType.Answer or OnboardingEntryType.Decision))
                    throw new ArgumentException("Only an answer/decision in the same item/module may be superseded.");
                if (await db.Entries.AnyAsync(e => e.SupersedesEntryId == priorId, ct)) throw new InvalidOperationException("This entry has already been superseded.");
            }
            var entry = Append(db, root, request.ModuleId, request.ItemId, request.EntryType, request.Content,
                request.Stage, request.SourceModuleId, request.SupersedesEntryId);
            if (item is not null) item.Stage = request.Stage;
            return entry.Id;
        }, ct);

    public Task<OnboardingResult> Promote(Guid companyId, Guid id, PromoteDiscovery request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Promote", request, null, request.ModuleId, async (db, root, _) =>
        {
            Reason(request.Reason); Module(root, request.ModuleId);
            var origin = await Entry(db, root, request.EntryId, ct);
            await Require(companyId, "Read", id, origin.ModuleId, ct);
            if (origin.EntryType != OnboardingEntryType.Note || origin.Stage != OnboardingStage.Discovery)
                throw new ArgumentException("Promote a discovery note.");
            if (!Sections(root).Any(s => s.ModuleId == request.ModuleId && s.Section.Id == request.SectionId))
                throw new ArgumentException("Choose a retained module section.");
            if (await db.Items.AnyAsync(i => i.SourceEntryId == origin.Id, ct)) throw new InvalidOperationException("Discovery has already been promoted.");
            var definition = new OnboardingItemDefinition { Id = "discovery." + origin.Id.ToString("N"), Title = request.Title,
                Kind = request.Kind, Required = request.Required, AnswerKind = request.Kind == OnboardingItemKind.Question ? OnboardingAnswerKind.Text : null };
            OnboardingCatalog.Validate(definition);
            var item = CreateItem(root, request.ModuleId, request.SectionId, definition);
            item.SourceEntryId = origin.Id; item.Stage = OnboardingStage.Requirement; db.Items.Add(item);
            Append(db, root, request.ModuleId, item.Id, OnboardingEntryType.StatusChange,
                new { Action = "Promoted", OriginEntryId = origin.Id, request.Reason }, OnboardingStage.Requirement, origin.ModuleId);
            return item.Id;
        }, ct);

    public Task<OnboardingResult> ChangeItem(Guid companyId, Guid id, Guid itemId, ChangeOnboardingItem request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "ChangeItem", request, itemId, null, async (db, root, item) =>
        {
            Reason(request.Reason);
            if (request.Status is null && !request.ChangeAssignee) throw new ArgumentException("Choose a status or assignment change.");
            var before = new { item!.Status, item.AssignedTo };
            if (request.Status is { } status)
            {
                if (!Enum.IsDefined(status) || status == OnboardingItemStatus.Completed)
                    throw new ArgumentException("Use explicit verification to complete an item.");
                if (status == OnboardingItemStatus.Skipped && item.Required) throw new InvalidOperationException("Required items cannot be skipped.");
                if (item.Status == OnboardingItemStatus.Completed && await db.Dependencies
                    .Join(db.Items, d => d.ItemId, i => i.Id, (d, i) => new { d.DependsOnItemId, i.Status })
                    .AnyAsync(x => x.DependsOnItemId == item.Id && x.Status == OnboardingItemStatus.Completed, ct))
                    throw new InvalidOperationException("Reopen completed dependents before this prerequisite.");
                item.Status = status; item.CompletedAt = null;
            }
            else Editable(item);
            if (request.ChangeAssignee)
            {
                if (request.AssignedTo is not null) OnboardingCatalog.Text(request.AssignedTo, 200);
                item.AssignedTo = request.AssignedTo;
            }
            Append(db, root, item.ModuleId, item.Id, OnboardingEntryType.StatusChange,
                new { Action = "Changed", Before = before, After = new { item.Status, item.AssignedTo }, request.Reason }, item.Stage ?? OnboardingStage.Requirement);
            return null;
        }, ct);

    public Task<OnboardingResult> Link(Guid companyId, Guid id, Guid itemId, LinkOnboardingReference request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Link", request, itemId, null, async (db, root, item) =>
        {
            Reason(request.Reason); Editable(item!);
            ArgumentNullException.ThrowIfNull(request.Reference);
            var allowed = Definition(item!).AllowedReferences;
            if (allowed.Count > 0 && !allowed.Contains(new OnboardingReferenceType(request.Reference.ModuleId, request.Reference.Kind)))
                throw new ArgumentException("This definition requires a different configuration reference type.");
            var trusted = await ValidateReference(companyId, request.Reference, ct);
            var previous = Reference(item!);
            item!.ConfigurationReference = OnboardingCatalog.Serialize(trusted); item.Stage = OnboardingStage.Configuration;
            Append(db, root, item.ModuleId, item.Id, OnboardingEntryType.StatusChange,
                new { Action = "ConfigurationLinked", Before = previous, Reference = trusted, request.Reason }, OnboardingStage.Configuration);
            return null;
        }, ct);

    private async Task<Dictionary<string, bool>> VerificationFacts(OnboardingDbContext db, CompanyOnboarding root, OnboardingItem item, CancellationToken ct)
    {
        var pending = await db.Dependencies.Where(d => d.CompanyId == root.CompanyId && d.OnboardingId == root.Id && d.ItemId == item.Id)
            .Join(db.Items, d => d.DependsOnItemId, i => i.Id, (d, i) => i.Status).AnyAsync(s => s != OnboardingItemStatus.Completed, ct);
        bool content = true;
        if (item.Kind is OnboardingItemKind.Question or OnboardingItemKind.Decision)
        {
            var type = item.Kind == OnboardingItemKind.Question ? OnboardingEntryType.Answer : OnboardingEntryType.Decision;
            var latest = await db.Entries.Where(e => e.CompanyId == root.CompanyId && e.OnboardingId == root.Id && e.ItemId == item.Id && e.EntryType == type)
                .OrderByDescending(e => e.Sequence).FirstOrDefaultAsync(ct);
            content = latest is not null;
            if (latest is not null && type == OnboardingEntryType.Answer)
                OnboardingCatalog.Answer(Definition(item), JsonSerializer.Deserialize<JsonElement>(latest.Content));
        }
        bool reference = !Definition(item).RequiresReference || item.ConfigurationReference is not null;
        if (Reference(item) is { } existing)
        {
            var current = await ValidateReference(root.CompanyId, existing, ct);
            // A retained version cannot be silently approved after the operational entity changed.
            reference = current.Version == existing.Version;
        }
        return new() { ["editable"] = item.Status is not (OnboardingItemStatus.Completed or OnboardingItemStatus.Skipped),
            ["dependencies"] = !pending, ["content"] = content, ["reference"] = reference };
    }

    public Task<OnboardingResult> Verify(Guid companyId, Guid id, Guid itemId, OnboardingCommand request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Verify", request, itemId, null, async (db, root, item) =>
        {
            Reason(request.Reason);
            Gate("Verify", true, await VerificationFacts(db, root, item!, ct));
            item!.Status = OnboardingItemStatus.Completed; item.CompletedAt = clock.GetUtcNow(); item.Stage = OnboardingStage.Verification;
            Append(db, root, item.ModuleId, item.Id, OnboardingEntryType.StatusChange,
                new { Action = "Verified", request.Reason, Reference = Reference(item) }, OnboardingStage.Verification);
            return null;
        }, ct);

    public Task<OnboardingResult> Complete(Guid companyId, Guid id, OnboardingCommand request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Complete", request, null, null, async (db, root, _) =>
        {
            Reason(request.Reason);
            Gate("Complete", true, new Dictionary<string, bool> { ["required"] = !await db.Items.AnyAsync(i => i.OnboardingId == id && i.Required && i.Status != OnboardingItemStatus.Completed, ct) });
            root.Status = OnboardingStatus.Completed; root.CompletedAt = clock.GetUtcNow();
            Append(db, root, "onboarding", null, OnboardingEntryType.StatusChange, new { Action = "Completed", request.Reason }, OnboardingStage.Verification);
            return null;
        }, ct);

    public Task<OnboardingResult> Cancel(Guid companyId, Guid id, OnboardingCommand request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "Cancel", request, null, null, (db, root, _) =>
        {
            Reason(request.Reason); root.Status = OnboardingStatus.Cancelled;
            Append(db, root, "onboarding", null, OnboardingEntryType.StatusChange, new { Action = "Cancelled", request.Reason }, OnboardingStage.Discovery);
            return Task.FromResult<Guid?>(null);
        }, ct);

    public Task<OnboardingResult> RegisterAttachment(Guid companyId, Guid id, RegisterOnboardingAttachment request, CancellationToken ct = default) =>
        Execute(companyId, id, request.CommandId, request.ExpectedVersion, "RegisterAttachment", request, null, null, async (db, root, _) =>
        {
            var entry = await Entry(db, root, request.EntryId, ct);
            await Require(companyId, "RegisterAttachment", id, entry.ModuleId, ct);
            if (entry.ItemId is { } itemId) Editable(await Item(db, root, itemId, ct));
            var file = request.File;
            ArgumentNullException.ThrowIfNull(file);
            OnboardingCatalog.Text(file.ObjectKey, 1024); OnboardingCatalog.Text(file.Filename, 255); OnboardingCatalog.Text(file.ContentType, 200);
            if (file.Size < 0 || file.Checksum?.Length > 200 || file.Filename.Contains('/') || file.Filename.Contains('\\'))
                throw new ArgumentException("Invalid attachment metadata.");
            var adapters = storage.ToArray();
            if (adapters.Length != 1 || !await adapters[0].Owns(companyId, entry.Id, file, ct))
                throw new InvalidOperationException("A trusted storage adapter must attest object ownership.");
            if (await db.Attachments.CountAsync(a => a.EntryId == entry.Id, ct) >= 100) throw new InvalidOperationException("At most 100 attachments per entry.");
            var attachment = new OnboardingAttachment { Id = Guid.NewGuid(), CompanyId = companyId, OnboardingId = id,
                EntryId = entry.Id, ObjectKey = file.ObjectKey, Filename = file.Filename, ContentType = file.ContentType, Size = file.Size, Checksum = file.Checksum };
            db.Attachments.Add(attachment); return attachment.Id;
        }, ct);
}
