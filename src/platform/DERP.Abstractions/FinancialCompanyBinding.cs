namespace DERP.Abstractions;

/// <summary>Optional host restriction connecting financial ownership to an existing database-company binding.</summary>
public interface IFinancialCompanyBinding
{
    Task RequireCompatible(Guid legalEntityId, CancellationToken cancellationToken = default);
}
