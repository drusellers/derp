using Microsoft.EntityFrameworkCore;

namespace DERP.Llm;

public sealed record CatalogPage(IReadOnlyList<CatalogProvider> Providers, IReadOnlyList<CatalogModel> Models, int Total, int Page);
public sealed class LlmCatalogQuery(LlmStore store)
{
    public async Task<CatalogPage> Read(string? provider, string? search, int page = 1, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        if (page is < 1 or > 100000 || search?.Length > 100 || provider?.Length > 200) throw new ArgumentException("Invalid catalog filter/page.");
        return await store.Transaction(async (db, token) =>
        {
            var providers = await db.CatalogProviders.AsNoTracking().OrderBy(p => p.Name).ToListAsync(token);
            var query = db.CatalogModels.AsNoTracking().Where(m => m.Available && m.TextOutput);
            if (!string.IsNullOrEmpty(provider)) query = query.Where(m => m.ProviderId == provider);
            if (!string.IsNullOrWhiteSpace(search)) query = query.Where(m => m.ModelId.Contains(search) || m.Name.Contains(search));
            return new CatalogPage(providers, await query.OrderBy(m => m.ProviderId).ThenBy(m => m.Name).ThenBy(m => m.ModelId)
                .Skip((page - 1) * 50).Take(50).ToListAsync(token), await query.CountAsync(token), page);
        }, ct, System.Data.IsolationLevel.RepeatableRead);
    }
}
