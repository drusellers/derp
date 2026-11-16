using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Onboarding;
using Microsoft.EntityFrameworkCore;

namespace DERP.Onboarding;

public sealed partial class OnboardingService
{
    public async Task<IReadOnlyList<OnboardingModuleSection>> Definitions(Guid companyId, CancellationToken ct = default)
    {
        await Require(companyId, "Read", Guid.Empty, null, ct);
        var sections = catalog.Snapshot();
        foreach (var section in sections) await Require(companyId, "Read", Guid.Empty, section.ModuleId, ct);
        return sections;
    }
    private static OnboardingSummary Summary(CompanyOnboarding root) => new(root.Id, root.CompanyId, root.Status, root.Version, root.CreatedAt);
    public Task<OnboardingPage<OnboardingSummary>> List(Guid companyId, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(companyId, Guid.Empty, async db =>
        {
            Page(limit, offset);
            var rows = await db.Onboardings.Where(r => r.CompanyId == companyId).OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip(offset).Take(limit).ToListAsync(ct);
            foreach (var row in rows) { await Require(companyId, "Read", row.Id, null, ct); await ReadModules(row, ct); }
            return new OnboardingPage<OnboardingSummary>(rows.Select(Summary).ToArray(), limit, offset);
        }, ct);
    public Task<OnboardingDetail> Detail(Guid companyId, Guid id, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            return new OnboardingDetail(Summary(root), Sections(root), root.DefinitionHash, root.StartedAt, root.CompletedAt);
        }, ct);
    public Task<OnboardingItemView> ItemDetail(Guid companyId, Guid id, Guid itemId, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            var item = await Item(db, root, itemId, ct);
            var dependencies = await db.Dependencies.Where(d => d.CompanyId == companyId && d.OnboardingId == id && d.ItemId == itemId)
                .Select(d => d.DependsOnItemId).ToListAsync(ct);
            return new OnboardingItemView(item.Id, item.ModuleId, item.SectionId, Definition(item), item.Status, item.AssignedTo,
                Reference(item), item.SourceEntryId, item.CompletedAt, dependencies, item.Stage, item.Version);
        }, ct);
    public Task<OnboardingPage<OnboardingItemView>> Items(Guid companyId, Guid id, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            Page(limit, offset); var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            var items = await db.Items.Where(i => i.CompanyId == companyId && i.OnboardingId == id).OrderBy(i => i.ModuleId).ThenBy(i => i.Order).ThenBy(i => i.Id).Skip(offset).Take(limit).ToListAsync(ct);
            var ids = items.Select(i => i.Id).ToArray();
            var dependencies = await db.Dependencies.Where(d => d.CompanyId == companyId && d.OnboardingId == id && ids.Contains(d.ItemId)).ToListAsync(ct);
            return new OnboardingPage<OnboardingItemView>(items.Select(i => new OnboardingItemView(i.Id, i.ModuleId, i.SectionId, Definition(i), i.Status, i.AssignedTo,
                Reference(i), i.SourceEntryId, i.CompletedAt, dependencies.Where(d => d.ItemId == i.Id).Select(d => d.DependsOnItemId).ToArray(), i.Stage, i.Version)).ToArray(), limit, offset);
        }, ct);
    public Task<OnboardingPage<OnboardingEntryView>> History(Guid companyId, Guid id, Guid? itemId = null, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            Page(limit, offset); var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            if (itemId is { } iid) _ = await Item(db, root, iid, ct);
            var rows = await db.Entries.Where(e => e.CompanyId == companyId && e.OnboardingId == id && (itemId == null || e.ItemId == itemId))
                .OrderByDescending(e => e.Sequence).Skip(offset).Take(limit).ToListAsync(ct);
            return new OnboardingPage<OnboardingEntryView>(rows.Select(e => new OnboardingEntryView(e.Id, e.ItemId, e.ModuleId, e.EntryType,
                JsonSerializer.Deserialize<JsonElement>(e.Content), e.AuthorId, e.CreatedAt, e.Sequence, e.Stage, e.SupersedesEntryId, e.SourceModuleId)).ToArray(), limit, offset);
        }, ct);
    public Task<IReadOnlyList<OnboardingAttachmentView>> Attachments(Guid companyId, Guid id, Guid entryId, CancellationToken ct = default) =>
        Read<IReadOnlyList<OnboardingAttachmentView>>(companyId, id, async db =>
        {
            var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct); _ = await Entry(db, root, entryId, ct);
            return await db.Attachments.Where(a => a.CompanyId == companyId && a.OnboardingId == id && a.EntryId == entryId).OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).Take(100)
                .Select(a => new OnboardingAttachmentView(a.Id, a.EntryId, new OnboardingFile(a.ObjectKey, a.Filename, a.ContentType, a.Size, a.Checksum))).ToListAsync(ct);
        }, ct);
    public Task<OnboardingProgress> Progress(Guid companyId, Guid id, string? moduleId = null, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            if (moduleId is not null) Module(root, moduleId);
            var items = await db.Items.Where(i => i.CompanyId == companyId && i.OnboardingId == id).ToListAsync(ct);
            var dependencies = await db.Dependencies.Where(d => d.CompanyId == companyId && d.OnboardingId == id).ToListAsync(ct);
            var selected = items.Where(i => moduleId is null || i.ModuleId == moduleId).ToArray();
            var completed = items.Where(i => i.Status == OnboardingItemStatus.Completed).Select(i => i.Id).ToHashSet();
            return new OnboardingProgress(moduleId, selected.Count(i => i.Required), selected.Count(i => i.Required && completed.Contains(i.Id)),
                selected.Count(i => !i.Required), selected.Count(i => !i.Required && completed.Contains(i.Id)), selected.Count(i => i.Status == OnboardingItemStatus.Skipped),
                selected.Count(i => !completed.Contains(i.Id) && dependencies.Any(d => d.ItemId == i.Id && !completed.Contains(d.DependsOnItemId))));
        }, ct);
    public Task<OperationPreview> Preview(Guid companyId, Guid id, string operation, Guid? itemId = null, CancellationToken ct = default) =>
        Read(companyId, id, async db =>
        {
            if (operation is not ("Verify" or "Complete" or "Cancel")) throw new ArgumentException("Preview Verify, Complete or Cancel.");
            var root = await Root(db, companyId, id, false, ct); await ReadModules(root, ct);
            var item = itemId is { } iid ? await Item(db, root, iid, ct) : null;
            bool permitted = await Allowed(companyId, operation, id, item?.ModuleId, ct);
            var facts = new Dictionary<string, bool>();
            if (permitted)
            {
                if (operation == "Verify")
                {
                    if (item is null) throw new ArgumentException("Verification preview requires an item.");
                    facts = await VerificationFacts(db, root, item, ct);
                }
                if (operation == "Complete") facts["required"] = !await db.Items.AnyAsync(i => i.OnboardingId == id && i.Required && i.Status != OnboardingItemStatus.Completed, ct);
            }
            var evaluation = OnboardingGraphs.Get(operation).Evaluate(node => node switch
            {
                "permitted" => permitted, "active" => root.Status == OnboardingStatus.InProgress, _ => facts.GetValueOrDefault(node, true)
            });
            return new OperationPreview(id, root.Version, clock.GetUtcNow(), operation, evaluation);
        }, ct);
}
