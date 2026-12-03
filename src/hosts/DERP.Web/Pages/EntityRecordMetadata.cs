namespace DERP.Web.Pages;

/// <summary>Presentation of existing audit timestamps, never a history/query service.</summary>
public sealed record EntityRecordMetadata(DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt);
