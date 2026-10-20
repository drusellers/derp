using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Customers;

public static class CustomerSearchExtensions
{
    /// <summary>
    /// Matches any plain-text token in number, name or primary contact fields.
    /// Filters inactive customers by default and ranks by relevance, then stable UUID.
    /// Requires the pg_search index; compose a bounded Take and execute asynchronously.
    /// </summary>
    public static IOrderedQueryable<CustomerSearchHit> SearchCustomers(
        this IQueryable<Customer> customers, string text, bool includeInactive = false)
    {
        ArgumentNullException.ThrowIfNull(customers);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        text = text.Trim();

        return customers
            .Where(c => includeInactive || c.IsActive)
            .Where(c => EF.Functions.MatchAny(c.Number, text)
                || EF.Functions.MatchAny(c.Name, text)
                || EF.Functions.MatchAny(c.ContactName, text)
                || EF.Functions.MatchAny(c.Email, text)
                || EF.Functions.MatchAny(c.Phone, text))
            .Select(c => new CustomerSearchHit
            {
                Id = c.Id,
                Number = c.Number,
                Name = c.Name,
                ContactName = c.ContactName,
                Email = c.Email,
                Phone = c.Phone,
                IsActive = c.IsActive,
                Score = EF.Functions.Score(c.Id)
            })
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Id);
    }
}
